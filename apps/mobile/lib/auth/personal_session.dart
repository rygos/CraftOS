import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:math';
import 'dart:typed_data';

import 'package:crypto/crypto.dart' show sha256;

import '../orders/assigned_orders.dart';
import '../offline/own_attendance.dart';
import '../offline/offline_identity.dart';
import '../offline/profile_store.dart';
import '../offline/unavailable_device.dart'
    if (dart.library.ui) '../offline/device_access.dart';

import 'first_registration_unavailable.dart'
    if (dart.library.ui) 'first_registration_device.dart';

part 'first_registration.dart';

enum PersonalFailure { invalid, unauthorized, forbidden, unavailable }

final class PersonalSessionException implements Exception {
  const PersonalSessionException(this.failure);
  final PersonalFailure failure;
}

Never _invalid() =>
    throw const PersonalSessionException(PersonalFailure.invalid);
Never _unavailable() =>
    throw const PersonalSessionException(PersonalFailure.unavailable);
Never _unauthorized() =>
    throw const PersonalSessionException(PersonalFailure.unauthorized);

final _uuidPattern = RegExp(
  r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
);
String _uuid(Object? value) {
  if (value is! String ||
      value.length != 36 ||
      !_uuidPattern.hasMatch(value) ||
      value == '00000000-0000-0000-0000-000000000000') {
    _invalid();
  }
  return value;
}

bool personalHttpsOrigin(Uri uri) =>
    uri.scheme == 'https' &&
    uri.hasAuthority &&
    uri.host.isNotEmpty &&
    uri.userInfo.isEmpty &&
    !uri.hasQuery &&
    !uri.hasFragment &&
    (uri.path.isEmpty || uri.path == '/');

final class OnlineChoice {
  const OnlineChoice(this.id, this.name);
  final String id;
  final String name;
}

final class TenantChoicePage {
  TenantChoicePage(List<OnlineChoice> choices, this.next)
    : choices = List.unmodifiable(choices);
  final List<OnlineChoice> choices;
  final String? next;
}

Map<String, dynamic> _object(Object? value, Set<String> keys) {
  if (value is! Map<String, dynamic> ||
      value.length != keys.length ||
      !keys.every(value.containsKey)) {
    _invalid();
  }
  return value;
}

OnlineChoice _choice(Map<String, dynamic> row) {
  final name = row['name'];
  if (name is! String ||
      name.isEmpty ||
      name.length > 120 ||
      name.trim() != name ||
      name.runes.any((r) => r < 32 || r == 127)) {
    _invalid();
  }
  return OnlineChoice(_uuid(row['id']), name);
}

DateTime _utc(Object? value) {
  if (value is! String || !value.endsWith('Z')) _invalid();
  final parsed = DateTime.tryParse(value);
  if (parsed == null || !parsed.isUtc) _invalid();
  return parsed;
}

Map<String, dynamic> _json(OrderHttpReply reply, Set<String> keys) {
  if (reply.status == 401) _unauthorized();
  if (reply.status == 403 || reply.status == 404) {
    throw const PersonalSessionException(PersonalFailure.forbidden);
  }
  if (reply.status != 200) _unavailable();
  try {
    validateMobileJsonMime(reply.mime);
    return _object(decodeStrictMobileJson(reply.body), keys);
  } on OrderReadException {
    _invalid();
  } on FormatException {
    _invalid();
  }
}

// One client per request makes cancellation close the actual connection,
// without changing another request's session. No redirects or transport logs.
Future<OrderHttpReply> _send(
  Uri origin,
  Uri path,
  OrderRequest cancellation, {
  required String method,
  String? access,
  Map<String, Object?>? body,
  int limit = assignedOrderBodyLimit,
  bool readCreated = false,
  bool strictBody = false,
  void Function(int)? statusObserved,
  Future<void> Function()? beforeWrite,
  void Function()? checkWrite,
}) async {
  if (!personalHttpsOrigin(origin) ||
      path.hasAuthority ||
      path.hasScheme ||
      path.hasFragment ||
      !path.path.startsWith('/api/v1/') ||
      origin.resolveUri(path).origin != origin.origin) {
    _invalid();
  }
  if (cancellation.isCancelled) _unavailable();
  final client = HttpClient()..connectionTimeout = const Duration(seconds: 8);
  unawaited(cancellation.cancelled.then((_) => client.close(force: true)));
  try {
    final request = await client
        .openUrl(method, origin.resolveUri(path))
        .timeout(const Duration(seconds: 8));
    if (cancellation.isCancelled) _unavailable();
    // A connection can take time to establish. The first-use transport
    // must resample its original clock before sending even the headers.
    if (beforeWrite != null) await beforeWrite();
    checkWrite?.call();
    request.followRedirects = false;
    request.headers.set(HttpHeaders.acceptHeader, 'application/json');
    if (access != null) {
      request.headers.set(HttpHeaders.authorizationHeader, 'Bearer $access');
    }
    if (body != null) {
      request.headers.contentType = ContentType.json;
      request.write(jsonEncode(body));
    }
    checkWrite?.call();
    final response = await request.close().timeout(const Duration(seconds: 8));
    // Always observe an actual 401 for this captured personal session, even
    // if cancellation or a context switch arrived before its body.
    statusObserved?.call(response.statusCode);
    if (cancellation.isCancelled) _unavailable();
    if (response.statusCode != 200 &&
        !(readCreated && response.statusCode == 201)) {
      return OrderHttpReply(response.statusCode, '', '');
    }
    final rawTypes = response.headers[HttpHeaders.contentTypeHeader];
    if (rawTypes == null || rawTypes.length != 1) _invalid();
    final mime = rawTypes.single;
    try {
      validateMobileJsonMime(mime);
    } on OrderReadException {
      _invalid();
    }
    final bytes = <int>[];
    await response
        .forEach((chunk) {
          if (cancellation.isCancelled) _unavailable();
          if (bytes.length + chunk.length > limit) {
            if (strictBody) _invalid();
            _unavailable();
          }
          bytes.addAll(chunk);
        })
        .timeout(const Duration(seconds: 8));
    if (cancellation.isCancelled) _unavailable();
    try {
      return OrderHttpReply(response.statusCode, mime, utf8.decode(bytes));
    } on FormatException {
      if (strictBody) _invalid();
      _unavailable();
    }
  } on PersonalSessionException {
    rethrow;
  } catch (_) {
    _unavailable();
  } finally {
    client.close(force: true);
  }
}

/// Personal online session owner. Nothing persists outside this instance.
/// The selected company is navigation context only; server rights always
/// determine actual mobile orders and current branch/person authorization.
final class PersonalOnlineSession {
  PersonalOnlineSession._(
    this.origin,
    this.sessionId,
    this._access,
    this._expires,
    Duration lifetime,
  ) : _lifetime = lifetime {
    _elapsed.start();
    _timer = Timer(lifetime, invalidate);
  }

  final Uri origin;
  final String sessionId;
  final DateTime _expires;
  final Duration _lifetime;
  final Stopwatch _elapsed = Stopwatch();
  String? _access;
  Timer? _timer;
  final _requests = <OrderRequest>{};
  final _events = StreamController<void>.broadcast(sync: true);
  Stream<void> get invalidations => _events.stream;
  final _selectionEvents = StreamController<void>.broadcast(sync: true);
  /// Cancellation notification only: no scope, token or authority is exposed.
  Stream<void> get selectionChanges => _selectionEvents.stream;
  bool get isValid =>
      _access != null &&
      _elapsed.elapsed < _lifetime &&
      DateTime.now().toUtc().isBefore(_expires);

  final _choices = <String>{};
  final _companies = <String>{};
  String? _tenant;
  AssignedOrderSession? _orders;
  int _generation = 0;
  final _offlineQueues = <DeviceProfile,DeviceQueue>{};
  Future<bool>? _knownLossTask;
  OwnDeviceEnrollmentIntent? _enrollmentIntent;
  bool _enrollmentPreparationUsed = false;
  Object _latestDirectoryRead = Object();
  OrderRequest? _firstUseInFlight;
  final _pendingBindings = <Object, DeviceProfile>{};

  static Future<PersonalOnlineSession> signIn(
    Uri origin, {
    required String handle,
    required String password,
    String? code,
    required OrderRequest cancellation,
  }) async {
    if (!personalHttpsOrigin(origin) ||
        handle.trim().isEmpty ||
        handle.length > 256 ||
        password.isEmpty ||
        password.length > 1024 ||
        (code != null &&
            (code.length != 6 || !RegExp(r'^[0-9]{6}$').hasMatch(code)))) {
      _invalid();
    }
    final roundTrip = Stopwatch()..start();
    final reply = await _send(
      origin,
      Uri(path: '/api/v1/auth/login'),
      cancellation,
      method: 'POST',
      limit: 4096,
      body: {
        'handle': handle.trim(),
        'password': password,
        'device': 'CraftOS Mobil',
        'code': ?code,
      },
    );
    final json = _json(reply, {
      'access',
      'sessionId',
      'expiresAt',
      'absoluteEnd',
    });
    final access = json['access'];
    if (access is! String ||
        access.length != 67 ||
        !RegExp(r'^ss_[0-9a-f]{64}$').hasMatch(access)) {
      _invalid();
    }
    final id = _uuid(json['sessionId']);
    final expires = _utc(json['expiresAt']);
    final absoluteEnd = _utc(json['absoluteEnd']);
    if (!expires.isBefore(absoluteEnd) || cancellation.isCancelled) _invalid();
    final now = DateTime.now().toUtc();
    final serverRemaining = expires.difference(now);
    final cap = const Duration(minutes: 30) - roundTrip.elapsed;
    final lifetime = serverRemaining < cap ? serverRemaining : cap;
    if (lifetime <= Duration.zero) _unauthorized();
    return PersonalOnlineSession._(origin, id, access, expires, lifetime);
  }

  void _requireActive() {
    if (!isValid) {
      invalidate();
      _unauthorized();
    }
  }

  void _cancelRequests() {
    for (final request in _requests.toList()) {
      request.cancel();
    }
    _requests.clear();
  }

  void clearSelection() {
    _generation++;
    _cancelRequests();
    _orders?.invalidate();
    _orders = null;
    _tenant = null;
    _companies.clear();
    _choices.clear();
    if (!_selectionEvents.isClosed) _selectionEvents.add(null);
  }

  void invalidate() {
    if (_access == null) return;
    _access = null;
    _timer?.cancel();
    _timer = null;
    clearSelection();
    _events.add(null);
    unawaited(_events.close());
    unawaited(_selectionEvents.close());
  }

  // A local timer or navigation cancellation is not a server revocation.
  // Only an observed server 401 or deliberate logout invokes this path.
  Future<bool> _knownLoss() {
    final prior = _knownLossTask;
    if (prior != null) return prior;
    final locks = _offlineQueues.values.map((queue) async {
      try {
        await queue.lockForSessionLoss(this);
        return true;
      } catch (_) {
        return false;
      }
    }).toList();
    invalidate();
    return _knownLossTask = Future.wait(locks).then((results) {
      final ok = results.every((value) => value);
      if (ok) {
        _offlineQueues.clear();
      } else {
        // A failed seal is not a permanent success. Explicit retry remains
        // possible without restoring a bearer or granting local access.
        _knownLossTask = null;
      }
      return ok;
    });
  }

  /// Local sign out always happens first. A false result means the server
  /// revocation could not be confirmed; the old token is not restored.
  Future<bool> logout() async {
    final access = _access;
    final locked = _knownLoss();
    if (access == null) {
      await locked;
      return false;
    }
    try {
      final reply = await _send(
        origin,
        Uri(path: '/api/v1/sessions/$sessionId'),
        OrderRequest(),
        method: 'DELETE',
        access: access,
        limit: 4096,
      );
      return await locked && (reply.status == 204 || reply.status == 401);
    } catch (_) {
      await locked;
      return false;
    }
  }

  Future<OrderHttpReply> _get(
    Uri path,
    OrderRequest cancellation,
    int generation, {
    int limit = assignedOrderBodyLimit,
  }) async {
    _requireActive();
    if (generation != _generation || cancellation.isCancelled) _unavailable();
    final access = _access!;
    if (!_requests.add(cancellation)) _invalid();
    try {
      final reply = await _send(
        origin,
        path,
        cancellation,
        method: 'GET',
        access: access,
        limit: limit,
        statusObserved: (status) {
          if (status == 401) unawaited(_knownLoss());
        },
      );
      _requireActive();
      if (generation != _generation || cancellation.isCancelled) _unavailable();
      return reply;
    } finally {
      _requests.remove(cancellation);
    }
  }

  Future<TenantChoicePage> tenants({String? after}) async {
    _requireActive();
    clearSelection();
    final generation = _generation;
    final page = await _get(
      Uri(
        path: '/api/v1/tenants/choices',
        queryParameters: after == null ? null : {'after': _uuid(after)},
      ),
      OrderRequest(),
      generation,
    );
    final json = _json(page, {'items', 'next'});
    final raw = json['items'];
    if (raw is! List || raw.length > 12) _invalid();
    final choices = raw
        .map((row) => _choice(_object(row, {'id', 'name'})))
        .toList();
    String? prior = after;
    for (final choice in choices) {
      if (prior != null && choice.id.compareTo(prior) >= 0) _invalid();
      prior = choice.id;
    }
    final next = json['next'] == null ? null : _uuid(json['next']);
    // The server may omit a membership revoked between page selection and name read.
    if (next != null &&
        ((after != null && next.compareTo(after) >= 0) ||
            (choices.isNotEmpty && next.compareTo(choices.last.id) > 0))) {
      _invalid();
    }
    _requireActive();
    if (generation != _generation) _unavailable();
    _choices.addAll(choices.map((choice) => choice.id));
    return TenantChoicePage(choices, next);
  }

  Future<List<OnlineChoice>> companies(String tenantId) async {
    _requireActive();
    final tenant = _uuid(tenantId);
    if (!_choices.contains(tenant)) _invalid();
    _generation++;
    _cancelRequests();
    _orders?.invalidate();
    _orders = null;
    _tenant = null;
    _companies.clear();
    if (!_selectionEvents.isClosed) _selectionEvents.add(null);
    final generation = _generation;
    final reply = await _get(
      Uri(path: '/api/v1/tenants/$tenant/organization'),
      OrderRequest(),
      generation,
    );
    final json = _json(reply, {'revision', 'groups', 'companies', 'selected'});
    if (json['revision'] is! int ||
        (json['revision'] as int) < 1 ||
        json['selected'] != null ||
        json['groups'] is! List) {
      _invalid();
    }
    final rows = json['companies'];
    if (rows is! List || rows.length > 1000) _invalid();
    final choices = <OnlineChoice>[];
    final seen = <String>{};
    for (final raw in rows) {
      final company = _object(raw, {'id', 'name', 'groupId'});
      if (company['groupId'] != null) _uuid(company['groupId']);
      final choice = _choice(company);
      if (!seen.add(choice.id)) _invalid();
      choices.add(choice);
    }
    _requireActive();
    if (generation != _generation) _unavailable();
    _tenant = tenant;
    _companies.addAll(seen);
    return List.unmodifiable(choices);
  }

  /// Only the concrete, active DeviceQueue attempt can use the typed
  /// attendance transport. Its constructor and native-sign input are private
  /// to the protected profile library. No caller-supplied grant or signer.
  Future<QueueItem> deliverOwnAttendance(
    AttendanceDeliveryAttempt attempt,
  ) async {
    _requireActive();
    final generation = _generation;
    final selection = _orders;
    final cancellation = attempt.cancellation;
    final capture = attempt.capture;
    final scope = capture.operation.scope.profile;
    if (!attempt.belongsTo(this) ||
        selection == null ||
        !selection.isValid ||
        _tenant != scope.tenant ||
        selection.tenantId != scope.tenant ||
        selection.companyId != scope.company ||
        origin.origin != capture.origin ||
        cancellation.isCancelled ||
        _requests.contains(cancellation)) {
      _invalid();
    }
    void selected() {
      _requireActive();
      if (generation != _generation ||
          !identical(selection, _orders) ||
          !selection.isValid ||
          cancellation.isCancelled) {
        _unavailable();
      }
    }

    Future<AttendanceGrantContext> check([AttendanceGrantContext? expected]) async {
      selected();
      final AttendanceGrantContext actual;
      try {
        actual = await attempt.revalidate();
      } catch (_) {
        _unavailable();
      }
      selected();
      if (!actual.matches(
            capture, origin.origin, sessionId, DateTime.now().toUtc(),
          ) ||
          (expected != null && !actual.same(expected))) {
        throw const PersonalSessionException(PersonalFailure.forbidden);
      }
      return actual;
    }

    _requests.add(cancellation);
    try {
      final grant = await check();
      final AttendanceDelivery delivery;
      try {
        delivery = await AttendanceDelivery.prepare(capture, grant, attempt.sign);
      } catch (_) {
        _unavailable();
      }
      await check(grant);
      final body = delivery.body;
      if (utf8.encode(jsonEncode(body)).length > 65536) _invalid();
      final reply = await _send(
        origin,
        delivery.path,
        cancellation,
        method: 'POST',
        access: _access!,
        body: body,
        limit: 4096,
        readCreated: true,
        statusObserved: (status) {
          if (status == 401) unawaited(_knownLoss());
        },
      );
      await check(grant);
      // A 403/404 can be specific to the original historical capture.
      // It is not by itself proof that the current offline grant is revoked.
      if (reply.status == 403 || reply.status == 404) {
        await attempt.recheckAfterDenied();
        throw const PersonalSessionException(PersonalFailure.forbidden);
      }
      if (reply.status != 200 && reply.status != 201) _unavailable();
      final AttendanceReceipt receipt;
      try {
        receipt = AttendanceReceipt.verify(capture, reply);
      } on FormatException {
        _invalid();
      }
      await check(grant);
      // Keep this exact selection's cancellation registered through the
      // guarded local commit, not merely through HTTP receipt parsing.
      final result = await attempt.commitVerifiedReceipt(receipt);
      selected();
      return result;
    } finally {
      _requests.remove(cancellation);
    }
  }

  /// A local navigation predicate only, never server authorization.
  bool hasSelectedOfflineQueue(DeviceQueue queue) {
    final selected = _orders;
    final scope = queue.scope;
    final p = scope.profile;
    return isValid &&
        selected != null && selected.isValid &&
        _tenant == p.tenant &&
        selected.tenantId == p.tenant &&
        selected.companyId == p.company &&
        queue.origin.origin == origin.origin &&
        [p.tenant,p.company,p.user,scope.membership,p.device].every(validOfflineId);
  }

  // An exact selection generation is a cancellation boundary, not a
  // server-issued authority or a bearer.
  int? offlineSelectionGeneration(DeviceQueue queue) =>
      hasSelectedOfflineQueue(queue) ? _generation : null;

  /// Only the selected, authenticated personal scope may issue device grants.
  /// This fixed typed transport never exposes a token or arbitrary URL/body.
  Future<PersonalOfflineGrantAuthority> bindOfflineQueue(
    DeviceQueue queue,
    OrderRequest cancellation,
  ) async {
    _requireActive();
    if (!hasSelectedOfflineQueue(queue)) throw const OfflineUnavailable();
    final scope = queue.scope;
    void excludeFirstUse() {
      final attempt = _enrollmentIntent;
      if (attempt != null && attempt._sameOwner(scope) &&
          (scope.profile.device == attempt._device || _firstUseInFlight != null)) {
        // No competing binding for this owner during first use. The
        // candidate itself stays excluded even after a lost receipt.
        throw const OfflineUnavailable();
      }
    }
    excludeFirstUse();
    final pending = Object();
    _pendingBindings[pending] = scope;
    try {
      final authority = PersonalOfflineGrantAuthority._(this, queue, _orders!, _generation);
      final first = await authority._read(null, cancellation);
      authority._check(cancellation);
      excludeFirstUse();
      authority._first = first;
      // Register the exact queue only after the actual server identity matches.
      _offlineQueues[scope] = queue;
      return authority;
    } finally {
      _pendingBindings.remove(pending);
    }
  }

  /// Read exactly one bounded page of the currently selected personal
  /// device directory. It does not construct a device, open native keys,
  /// register a queue, or authorize offline use.
  Future<OwnDeviceProfilePage> ownDeviceProfiles({
    OwnDeviceProfilePage? previous,
    required OrderRequest cancellation,
  }) async {
    _requireActive();
    final selected = _orders;
    final generation = _generation;
    if (selected == null || !selected.isValid || cancellation.isCancelled ||
        _requests.contains(cancellation)) {
      _invalid();
    }
    String? after;
    if (previous != null) {
      if (!identical(previous._owner, this) ||
          !previous.isCurrent ||
          previous._next == null) {
        _invalid();
      }
      after = previous._next;
    }
    return _ownDevicePage(selected, generation, cancellation, after,
        previous?._scope);
  }

  Future<OwnDeviceProfilePage> _ownDevicePage(
    AssignedOrderSession selected,
    int generation,
    OrderRequest cancellation,
    String? after,
    _OwnDirectoryScope? expectedScope,
  ) async {
    if (_requests.contains(cancellation)) _invalid();
    // A refresh, even if it fails or completes out of order, supersedes an
    // old empty-page observation for first use. It never unlocks anything.
    final observation = _latestDirectoryRead = Object();
    _firstUseInFlight?.cancel();
    final reply = await _get(
      Uri(
        path: '/api/v1/tenants/${selected.tenantId}/identity/companies/${selected.companyId}/offline-access',
        queryParameters: after == null ? null : {'after': after},
      ),
      cancellation,
      generation,
      limit: 32768,
    );
    final raw = _json(reply, {'scope', 'hours', 'serverTime', 'devices', 'next'});
    final identity = _object(raw['scope'], {
      'tenantId', 'companyId', 'userId', 'membershipId', 'sessionId',
    });
    final scope = (
      tenant: _uuid(identity['tenantId']),
      company: _uuid(identity['companyId']),
      account: _uuid(identity['userId']),
      membership: _uuid(identity['membershipId']),
      session: _uuid(identity['sessionId']),
    );
    if (scope.tenant != selected.tenantId ||
        scope.company != selected.companyId ||
        scope.session != sessionId ||
        (expectedScope != null && expectedScope != scope)) {
      _invalid();
    }
    final hours = raw['hours'];
    final devices = raw['devices'];
    if (hours is! int || hours < 1 || hours > 720 ||
        devices is! List || devices.length > 25) {
      _invalid();
    }
    final heads = <PersonalDeviceHead>[];
    String? last = after;
    final DateTime observedAt;
    try {
      observedAt = offlineUtc(raw['serverTime']);
      for (final item in devices) {
        final head = _deviceHead(item);
        if (!_consistentDirectoryTime(head, observedAt)) _invalid();
        if (last != null && head.device.compareTo(last) <= 0) _invalid();
        last = head.device;
        heads.add(head);
      }
    } catch (_) {
      _invalid();
    }
    final next = raw['next'] == null ? null : _uuid(raw['next']);
    if (next != null && (heads.length != 25 || next != last || next == after)) {
      _invalid();
    }
    _requireActive();
    if (generation != _generation ||
        !identical(selected, _orders) ||
        !selected.isValid || cancellation.isCancelled) {
      _unavailable();
    }
    return OwnDeviceProfilePage._(
      this, selected, generation, cancellation, scope, heads, next, observedAt, after, hours, observation,
    );
  }

  /// Prepare exactly one explicit first-use intent for this personal login.
  /// Preparing an intent has no native or HTTP side effects. Confirmation
  /// consumes this exact intent once. No shipping platform supports it yet.
  OwnDeviceEnrollmentIntent? prepareOwnDeviceEnrollment(
    OwnDeviceProfilePage page, {
    required OrderRequest cancellation,
  }) {
    if (_enrollmentPreparationUsed || !identical(page._owner, this) ||
        !page.isCurrent || page._after != null ||
        cancellation.isCancelled || _requests.contains(cancellation)) {
      return null;
    }
    _enrollmentPreparationUsed = true;
    try {
      final random = Random.secure();
      final device = _enrollmentUuid(random);
      final request = _enrollmentUuid(random);
      if (device == request) return null;
      return _enrollmentIntent = OwnDeviceEnrollmentIntent._(
        page, cancellation, device, request,
      );
    } catch (_) {
      return null;
    }
  }

  /// Unregistered read-only diagnostic: no queue ownership or grant is
  /// established, and the result is never usable as an authorization.
  Future<bool> inspectOwnDeviceProfile(
    OwnDeviceProfilePage page,
    int index, {
    required OrderRequest cancellation,
  }) async {
    if (!identical(page._owner, this) || !page.isCurrent ||
        cancellation.isCancelled || _requests.contains(cancellation) ||
        index < 0 || index >= page._heads.length) {
      return false;
    }
    final head = page._heads[index];
    if (head.state != 'active' || head.expires == null ||
        !head.expires!.isAfter(page._observedAt) ||
        page._observedAt.isBefore(head.issued)) {
      return false;
    }
    final choice = OwnDeviceInspection._(page, head, cancellation);
    final identity = page._scope;
    final queue = DeviceQueue((
      profile: (tenant: identity.tenant, company: identity.company,
          user: identity.account, device: head.device),
      membership: identity.membership,
    ), origin);
    try {
      final result = await queue.inspectExistingSelection(choice);
      choice.requireCurrent(queue);
      return result;
    } catch (_) {
      return false;
    }
  }

  /// Revalidates an exact *already bound* same-session queue only.
  /// No new queue is created or published, including on fresh login.
  Future<bool> activateBoundOwnDeviceProfile(
    OwnDeviceProfilePage page,
    int index, {
    required OrderRequest cancellation,
  }) async {
    if (!identical(page._owner, this) || !page.isCurrent ||
        cancellation.isCancelled || _requests.contains(cancellation) ||
        index < 0 || index >= page._heads.length) {
      return false;
    }
    final head = page._heads[index];
    if (head.state != 'active' || head.expires == null ||
        !head.expires!.isAfter(page._observedAt) ||
        page._observedAt.isBefore(head.issued)) {
      return false;
    }
    final identity = page._scope;
    final queue = _offlineQueues[(
      profile: (tenant: identity.tenant, company: identity.company,
          user: identity.account, device: head.device),
      membership: identity.membership,
    )];
    if (queue == null) return false;
    final choice = OwnDeviceInspection._(page, head, cancellation, activate: true);
    try {
      final result = await queue.activateBoundSelection(choice);
      choice.requireCurrent(queue);
      return result;
    } catch (_) {
      return false;
    }
  }

  AssignedOrderSession selectCompany(String companyId) {
    _requireActive();
    final company = _uuid(companyId);
    final tenant = _tenant;
    if (tenant == null || !_companies.contains(company)) _invalid();
    _generation++;
    _cancelRequests();
    _orders?.invalidate();
    final transport = _ScopedOrders(this, tenant, company, _generation);
    final selected = _orders = AssignedOrderSession(
      tenantId: tenant,
      companyId: company,
      transport: transport,
    );
    if (!_selectionEvents.isClosed) _selectionEvents.add(null);
    return selected;
  }
}

final class _ScopedOrders implements AssignedOrderTransport {
  const _ScopedOrders(this.owner, this.tenant, this.company, this.generation);
  final PersonalOnlineSession owner;
  final String tenant, company;
  final int generation;

  @override
  Future<OrderHttpReply> get(Uri path, OrderRequest request) async {
    final prefix =
        '/api/v1/tenants/$tenant/scheduling/companies/$company/mobile-orders';
    if (path.hasScheme ||
        path.hasAuthority ||
        path.hasFragment ||
        (path.path != prefix && !path.path.startsWith('$prefix/'))) {
      _invalid();
    }
    if (path.path == prefix) {
      if (path.queryParametersAll.isNotEmpty &&
          (path.queryParametersAll.length != 1 ||
              path.queryParametersAll['after']?.length != 1)) {
        _invalid();
      }
      final after = path.queryParameters['after'];
      if (after != null) _uuid(after);
    } else {
      if (path.hasQuery) _invalid();
      final tail = path.path.substring(prefix.length + 1);
      if (tail.length < 36) _invalid();
      final assignment = _uuid(tail.substring(0, 36));
      if (tail != assignment &&
          tail != '$assignment/labels-v1' &&
          tail != '$assignment/labels-v2') {
        _invalid();
      }
    }
    return owner._get(path, request, generation);
  }
}


/// A validated fixed directory page for one authenticated own-device scope.
typedef PersonalDeviceHead = ({
  String device,
  int revision,
  DateTime issued,
  DateTime? expires,
  String state,
});
typedef PersonalDevicePage = ({
  List<PersonalDeviceHead> devices,
  String? next,
  DateTime server,
});
PersonalDeviceHead _deviceHead(Object? raw) {
  final item = _object(raw, {'deviceId','revision','recordedAt','expiresAt','state'});
  final device = _uuid(item['deviceId']);
  final revision = item['revision'];
  final state = item['state'];
  final issued = offlineUtc(item['recordedAt']);
  final expires = item['expiresAt'] == null ? null : offlineUtc(item['expiresAt']);
  if (revision is! int || revision <= 0 ||
      state is! String || !['active','expired','reauthorization-required','revoked'].contains(state) ||
      (state == 'revoked' ? expires != null : expires == null) ||
      (expires != null && (!expires.isAfter(issued) ||
          expires.difference(issued) > const Duration(hours: 720)))) {
    throw const OfflineOnlineFailure(authoritative: true);
  }
  return (device:device, revision:revision, issued:issued, expires:expires, state:state);
}

// OfflineAccess.View uses the same server instant for every directory row.
// A clock rollback or a changed issuer/workplace can require reauthorization.
// A consistent report alone proves neither local possession nor authority.
bool _consistentDirectoryTime(PersonalDeviceHead head, DateTime observedAt) {
  final expiry = head.expires;
  if (expiry == null) return head.state == 'revoked';
  if (!observedAt.isBefore(expiry)) return head.state == 'expired';
  return head.state == 'reauthorization-required' ||
      (head.state == 'active' && !observedAt.isBefore(head.issued));
}

typedef PersonalIssuedGrant = ({PersonalDeviceHead grant, DateTime server});

typedef _OwnDirectoryScope = ({
  String tenant,
  String company,
  String account,
  String membership,
  String session,
});

/// A one-page, generation-bound online observation. Account and membership
/// are pinned from the server, not returned to the view. Display rows are
/// not authority to unlock or issue a grant.
final class OwnDeviceProfilePage {
  OwnDeviceProfilePage._(
    this._owner, this._selection, this._generation, this._cancellation,
    this._scope, List<PersonalDeviceHead> heads, this._next, this._observedAt,
    this._after, this._hours, this._observation,
  ) : _heads = List.unmodifiable(heads);

  final PersonalOnlineSession _owner;
  final AssignedOrderSession _selection;
  final int _generation;
  final OrderRequest _cancellation;
  final _OwnDirectoryScope _scope;
  final List<PersonalDeviceHead> _heads;
  final String? _next;
  final DateTime _observedAt;
  final String? _after;
  final int _hours;
  final Object _observation;

  bool get isCurrent => _owner.isValid &&
      identical(_owner._orders, _selection) &&
      _selection.isValid && _owner._generation == _generation &&
      !_cancellation.isCancelled;

  int get count => isCurrent ? _heads.length : 0;
  bool get hasNext => isCurrent && _next != null;
  DateTime? get observedAt => isCurrent ? _observedAt : null;

  // Full device ID is necessary for disambiguation: the existing directory
  // has no name or current-device marker. It is not a local vault locator.
  ({String device, String state, DateTime? expires})? displayAt(int index) {
    if (!isCurrent || index < 0 || index >= _heads.length) return null;
    final head = _heads[index];
    return (device: head.device, state: head.state, expires: head.expires);
  }
}

String _enrollmentUuid(Random random) {
  final bytes = List.generate(16, (_) => random.nextInt(256));
  bytes[6] = (bytes[6] & 15) | 64;
  bytes[8] = (bytes[8] & 63) | 128;
  final hex = bytes.map((byte) => byte.toRadixString(16).padLeft(2, '0')).join();
  return '${hex.substring(0, 8)}-${hex.substring(8, 12)}-'
      '${hex.substring(12, 16)}-${hex.substring(16, 20)}-${hex.substring(20)}';
}

/// An explicit, one-use intent. No access token or request ID is exposed
/// to the view. A stale, consumed or uncertain intent cannot be replaced.
final class OwnDeviceEnrollmentIntent {
  OwnDeviceEnrollmentIntent._(
    this._page, this._cancellation, this._device, this._request,
  );
  final OwnDeviceProfilePage _page;
  final OrderRequest _cancellation;
  final String _device;
  final String _request;

  bool _sameOwner(DeviceProfile other) =>
      other.profile.tenant == _page._scope.tenant &&
      other.profile.company == _page._scope.company &&
      other.profile.user == _page._scope.account &&
      other.membership == _page._scope.membership;

  bool _consumed = false;
  bool get _selected => identical(_page._owner._enrollmentIntent, this) &&
      _page.isCurrent && !_cancellation.isCancelled && _device != _request;
  bool get isCurrent => !_consumed && _selected;

  /// No UI caller. An unavailable native protocol denies before reservation.
  /// Even an exact acknowledgement here cannot publish or reopen a queue.
  Future<FirstRegistrationResult> confirmFirstRegistration() {
    if (!isCurrent) return Future.value(FirstRegistrationResult.unavailable);
    _consumed = true;
    return _FirstRegistration(this).run();
  }

  // A candidate identifier only, never evidence of a registered device.
  String? get candidateDeviceId => isCurrent ? _device : null;
}

/// Private-construction, exact-row capability for the protected storage
/// diagnostic only. It is not a grant and is never returned to the UI.
final class OwnDeviceInspection {
  OwnDeviceInspection._(this._page, this._head, this._cancellation,
      {this._activate = false});
  final bool _activate;
  bool _used = false;
  bool _knownLoss = false;
  bool get observedKnownLoss => _activate && _knownLoss;

  void consumeActivation(DeviceQueue queue) {
    requireCurrent(queue);
    if (!_activate || _used || !isBoundQueue(queue)) {
      throw const OfflineUnavailable();
    }
    _used = true;
  }

  bool isBoundQueue(DeviceQueue queue) => _activate &&
      identical(_page._owner._offlineQueues[queue.scope], queue);

  bool isBoundOwner(PersonalOnlineSession? owner) =>
      identical(owner, _page._owner);
  final OwnDeviceProfilePage _page;
  final PersonalDeviceHead _head;
  final OrderRequest _cancellation;

  String get session => _page._scope.session;

  bool allowsOwner(PersonalOnlineSession? owner) =>
      owner == null || identical(owner, _page._owner);

  void requireCurrent(DeviceQueue queue) {
    final s = _page._scope;
    final p = queue.scope.profile;
    if (!_page.isCurrent || _cancellation.isCancelled ||
        _page._owner.origin.origin != queue.origin.origin ||
        p.tenant != s.tenant || p.company != s.company ||
        p.user != s.account || queue.scope.membership != s.membership ||
        p.device != _head.device) {
      throw const OfflineUnavailable();
    }
  }

  bool matchesHead(int revision, int issued, int expires) =>
      revision == _head.revision &&
      issued == _head.issued.microsecondsSinceEpoch &&
      expires == _head.expires?.microsecondsSinceEpoch;

  Future<Duration> freshRemaining(DeviceQueue queue) async {
    requireCurrent(queue);
    final page = await _page._owner._ownDevicePage(
      _page._selection, _page._generation, _cancellation,
      _page._after, _page._scope,
    );
    requireCurrent(queue);
    final matches = page._heads.where((head) => head.device == _head.device);
    if (matches.length == 1 && _activate) {
      final actual = matches.single;
      final observed = page._observedAt;
      final newer = actual.revision > _head.revision &&
          !actual.issued.isBefore(_head.issued);
      final same = actual.revision == _head.revision &&
          actual.issued == _head.issued && actual.expires == _head.expires;
      final expires = actual.expires;
      // Match the server View contract: revocation is a new revision
      // without expiry, while an expired/reauthorization head has an
      // original expiry and a state consistent with server time.
      final denied = (newer && actual.state == 'revoked' && expires == null) ||
          ((newer || same) && expires != null &&
              ((actual.state == 'expired' && !observed.isBefore(expires)) ||
               (actual.state == 'reauthorization-required' && observed.isBefore(expires))));
      if (denied && !observed.isBefore(actual.issued) &&
          !observed.isBefore(_page._observedAt)) {
        _knownLoss = true;
      }
    }
    if (matches.length != 1 || matches.single != _head ||
        (page._observedAt.isBefore(_head.issued) ||
            page._observedAt.isBefore(_page._observedAt))) {
      throw const OfflineUnavailable();
    }
    final remaining = _head.expires!.difference(page._observedAt);
    if (remaining <= Duration.zero) throw const OfflineUnavailable();
    return remaining;
  }
}

/// No caller-constructible access capability or generic request method.
/// The first page comes from the same real directory read that binds scope.
final class PersonalOfflineGrantAuthority {
  PersonalOfflineGrantAuthority._(this._owner, this._queue, this._selection, this._generation);
  final PersonalOnlineSession _owner;
  final DeviceQueue _queue;
  final AssignedOrderSession _selection;
  final int _generation;
  PersonalDevicePage? _first;
  Uri get origin => _owner.origin;
  String get session => _owner.sessionId;
  DeviceProfile get scope => _queue.scope;
  String get _prefix =>
      '/api/v1/tenants/${scope.profile.tenant}/identity/companies/${scope.profile.company}/offline-access';

  void _check(OrderRequest cancellation) {
    if (!_owner.isValid ||
        _owner._generation != _generation ||
        !identical(_owner._orders, _selection) ||
        !_selection.isValid ||
        cancellation.isCancelled) {
      throw const OfflineOnlineFailure(authoritative: false);
    }
  }

  // This guard is also used after a native confirmation/clock sample and
  // immediately before a grant is installed. No expired/canceled authority.
  void requireCurrent() => _check(OrderRequest());

  Future<Map<String, dynamic>> _request(
    Uri path,
    OrderRequest cancellation, {
    Map<String, Object?>? body,
  }) async {
    _check(cancellation);
    if (_owner._requests.contains(cancellation)) {
      throw const OfflineOnlineFailure(authoritative: false);
    }
    final access = _owner._access!;
    var authoritative = false;
    _owner._requests.add(cancellation);
    try {
      final reply = await _send(
        origin, path, cancellation,
        method: body == null ? 'GET' : 'POST',
        access: access,
        body: body,
        limit: 32768,
        strictBody: true,
        statusObserved: (status) {
          authoritative = [400, 401, 403, 404, 409].contains(status);
          if (status == 401) unawaited(_owner._knownLoss());
        },
      );
      if (authoritative) throw const OfflineOnlineFailure(authoritative: true);
      _check(cancellation);
      if (reply.status != 200) {
        throw const OfflineOnlineFailure(authoritative: false);
      }
      final json = decodeStrictMobileJson(reply.body);
      if (json is! Map<String, dynamic>) {
        throw const OfflineOnlineFailure(authoritative: true);
      }
      return json;
    } on OfflineOnlineFailure {
      rethrow;
    } on PersonalSessionException catch (failure) {
      throw OfflineOnlineFailure(
        authoritative: authoritative || failure.failure == PersonalFailure.invalid,
      );
    } on OrderReadException {
      throw const OfflineOnlineFailure(authoritative: true);
    } on FormatException {
      throw const OfflineOnlineFailure(authoritative: true);
    } finally {
      _owner._requests.remove(cancellation);
    }
  }

  void _identity(Object? raw) {
    final id = _object(raw, {'tenantId','companyId','userId','membershipId','sessionId'});
    final p = scope.profile;
    if (id['tenantId'] != p.tenant ||
        id['companyId'] != p.company ||
        id['userId'] != p.user ||
        id['membershipId'] != scope.membership ||
        id['sessionId'] != session) {
      throw const OfflineOnlineFailure(authoritative: true);
    }
  }

  Future<PersonalDevicePage> _read(String? after, OrderRequest cancellation) async {
    final raw = await _request(
      Uri(path: _prefix, queryParameters: after == null ? null : {'after': _uuid(after)}),
      cancellation,
    );
    try {
      final value = _object(raw, {'scope','hours','serverTime','devices','next'});
      _identity(value['scope']);
      final devices = value['devices'];
      final hours = value['hours'];
      if (devices is! List || devices.length > 25 ||
          hours is! int || hours < 1 || hours > 720) {
        throw const OfflineOnlineFailure(authoritative: true);
      }
      final heads = <PersonalDeviceHead>[];
      String? last = after;
      for (final item in devices) {
        final head = _deviceHead(item);
        if (last != null && head.device.compareTo(last) <= 0) {
          throw const OfflineOnlineFailure(authoritative: true);
        }
        last = head.device;
        heads.add(head);
      }
      final next = value['next'] == null ? null : _uuid(value['next']);
      if (next != null && (heads.length != 25 || next != last || next == after)) {
        throw const OfflineOnlineFailure(authoritative: true);
      }
      _check(cancellation);
      return (devices:List<PersonalDeviceHead>.unmodifiable(heads),next:next,server:offlineUtc(value['serverTime']));
    } on OfflineOnlineFailure {
      rethrow;
    } catch (_) {
      throw const OfflineOnlineFailure(authoritative: true);
    }
  }

  Future<PersonalDevicePage> directory(String? after, {OrderRequest? cancellation}) async {
    final request = cancellation ?? OrderRequest();
    _check(request);
    final first = _first;
    _first = null;
    if (after == null && first != null) return first;
    return _read(after, request);
  }

  Future<PersonalIssuedGrant> issue(DeviceChallenge challenge, DeviceProof proof) async {
    if (challenge.session != session || !validOfflineId(challenge.request) ||
        challenge.revision < 0 || challenge.revision >= 9223372036854775807 ||
        proof.publicKey.length != 91 || proof.signature.length < 8 || proof.signature.length > 72) {
      throw const OfflineUnavailable();
    }
    _first = null;
    final cancellation = OrderRequest();
    final raw = await _request(
      Uri(path:'$_prefix/${scope.profile.device}/authorizations'),
      cancellation,
      body:{
        'requestId':challenge.request,
        'revision':challenge.revision,
        'publicKey':base64Encode(proof.publicKey),
        'signature':base64Encode(proof.signature),
      },
    );
    try {
      final value = _object(raw, {'scope','requestId','serverTime','grant'});
      _identity(value['scope']);
      final grant = _deviceHead(value['grant']);
      if (value['requestId'] != challenge.request || grant.device != scope.profile.device ||
          grant.revision != challenge.revision + 1 || grant.state != 'active') {
        throw const OfflineOnlineFailure(authoritative:true);
      }
      _check(cancellation);
      return (grant:grant,server:offlineUtc(value['serverTime']));
    } on OfflineOnlineFailure {
      rethrow;
    } catch (_) {
      throw const OfflineOnlineFailure(authoritative:true);
    }
  }
}
