import 'dart:async';
import 'dart:convert';
import 'dart:io';

import '../orders/assigned_orders.dart';
import '../offline/own_attendance.dart';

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
  void Function(int)? statusObserved,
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
    request.followRedirects = false;
    request.headers.set(HttpHeaders.acceptHeader, 'application/json');
    if (access != null) {
      request.headers.set(HttpHeaders.authorizationHeader, 'Bearer $access');
    }
    if (body != null) {
      request.headers.contentType = ContentType.json;
      request.write(jsonEncode(body));
    }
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
          if (cancellation.isCancelled || bytes.length + chunk.length > limit) {
            _unavailable();
          }
          bytes.addAll(chunk);
        })
        .timeout(const Duration(seconds: 8));
    if (cancellation.isCancelled) _unavailable();
    return OrderHttpReply(response.statusCode, mime, utf8.decode(bytes));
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
  bool get isValid =>
      _access != null &&
      _elapsed.elapsed < _lifetime &&
      DateTime.now().toUtc().isBefore(_expires);

  final _choices = <String>{};
  final _companies = <String>{};
  String? _tenant;
  AssignedOrderSession? _orders;
  int _generation = 0;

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
  }

  void invalidate() {
    if (_access == null) return;
    _access = null;
    _timer?.cancel();
    _timer = null;
    clearSelection();
    _events.add(null);
    unawaited(_events.close());
  }

  /// Local sign out always happens first. A false result means the server
  /// revocation could not be confirmed; the old token is not restored.
  Future<bool> logout() async {
    final access = _access;
    invalidate();
    if (access == null) return false;
    try {
      final reply = await _send(
        origin,
        Uri(path: '/api/v1/sessions/$sessionId'),
        OrderRequest(),
        method: 'DELETE',
        access: access,
        limit: 4096,
      );
      return reply.status == 204 || reply.status == 401;
    } catch (_) {
      return false;
    }
  }

  Future<OrderHttpReply> _get(
    Uri path,
    OrderRequest cancellation,
    int generation,
  ) async {
    _requireActive();
    if (generation != _generation || cancellation.isCancelled) _unavailable();
    final access = _access!;
    _requests.add(cancellation);
    try {
      final reply = await _send(
        origin,
        path,
        cancellation,
        method: 'GET',
        access: access,
        statusObserved: (status) {
          if (status == 401) invalidate();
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

  /// Narrow personal HTTPS delivery path. No access token or generic POST is
  /// exposed. The supplied capture, current exact grant and signer must come
  /// from the future protected DeviceQueue adapter: the native method for
  /// this different proof domain is intentionally not implemented here.
  /// A verified receipt is only a typed plan input; this method never closes
  /// the encrypted local queue or reinterprets a generic old time row.
  Future<AttendanceReceipt> deliverOwnAttendance({
    required AttendanceCaptureBinding capture,
    required AttendanceGrantContext? Function() currentGrant,
    required AttendanceSigner signer,
    required OrderRequest cancellation,
  }) async {
    _requireActive();
    final generation = _generation;
    final selection = _orders;
    final scope = capture.operation.scope.profile;
    if (selection == null ||
        !selection.isValid ||
        _tenant != scope.tenant ||
        selection.tenantId != scope.tenant ||
        selection.companyId != scope.company ||
        origin.origin != capture.origin ||
        cancellation.isCancelled ||
        _requests.contains(cancellation)) {
      _invalid();
    }
    AttendanceGrantContext check([AttendanceGrantContext? expected]) {
      _requireActive();
      if (generation != _generation ||
          !identical(selection, _orders) ||
          !selection.isValid ||
          cancellation.isCancelled) {
        _unavailable();
      }
      final AttendanceGrantContext? actual;
      try {
        actual = currentGrant();
      } catch (_) {
        _unavailable();
      }
      if (actual == null ||
          !actual.matches(
            capture,
            origin.origin,
            sessionId,
            DateTime.now().toUtc(),
          ) ||
          (expected != null && !actual.same(expected))) {
        throw const PersonalSessionException(PersonalFailure.forbidden);
      }
      return actual;
    }

    final grant = check();
    _requests.add(cancellation);
    try {
      final AttendanceDelivery delivery;
      try {
        delivery = await AttendanceDelivery.prepare(capture, grant, signer);
      } catch (_) {
        _unavailable();
      }
      check(grant);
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
          if (status == 401) invalidate();
        },
      );
      check(grant);
      if (reply.status == 403 || reply.status == 404) {
        throw const PersonalSessionException(PersonalFailure.forbidden);
      }
      if (reply.status != 200 && reply.status != 201) _unavailable();
      final AttendanceReceipt receipt;
      try {
        receipt = AttendanceReceipt.verify(capture, reply);
      } on FormatException {
        _invalid();
      }
      check(grant);
      return receipt;
    } finally {
      _requests.remove(cancellation);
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
    return _orders = AssignedOrderSession(
      tenantId: tenant,
      companyId: company,
      transport: transport,
    );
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
      _uuid(path.path.substring(prefix.length + 1));
      if (path.hasQuery) _invalid();
    }
    return owner._get(path, request, generation);
  }
}
