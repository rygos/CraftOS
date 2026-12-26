import 'dart:async';
import 'dart:convert';
import 'dart:io';

const assignedOrderPageSize = 25;
const assignedOrderBodyLimit = 64 * 1024;

/// Cancellation belongs to a single request. A transport must abort its
/// underlying request when [cancelled] completes (also check [isCancelled]
/// before sending). The view independently rejects every late response.
final class OrderRequest {
  final Completer<void> _cancelled = Completer<void>();

  Future<void> get cancelled => _cancelled.future;
  bool get isCancelled => _cancelled.isCompleted;

  void cancel() {
    if (!isCancelled) _cancelled.complete();
  }
}

/// A personal-session HTTP transport supplied by the containing app.
/// Resolve only the provided relative URI against the trusted configured
/// origin; no redirects, cache, automatic account switch, token logging or
/// fallback login. Enforce [assignedOrderBodyLimit] BEFORE buffering the body.
/// Do not construct this transport with API tokens or development credentials.
abstract interface class AssignedOrderTransport {
  Future<OrderHttpReply> get(Uri path, OrderRequest request);
}

final class OrderHttpReply {
  const OrderHttpReply(this.status, this.mime, this.body);
  final int status;
  final String mime;
  final String body;
}

/// A snapshot of the current personally authenticated scope. Replace this
/// object on every account, membership, branch, tenant, company or transport
/// change and set the view's session to null at sign-out. The transport must
/// never silently change its account. No credentials are stored by this module.
final class AssignedOrderSession {
  AssignedOrderSession({
    required String tenantId,
    required String companyId,
    required this.transport,
  }) : tenantId = _uuid(tenantId),
       companyId = _uuid(companyId);

  final String tenantId;
  final String companyId;
  final AssignedOrderTransport transport;
  final Completer<void> _invalidated = Completer<void>();
  final StreamController<void> _invalidationEvents =
      StreamController<void>.broadcast(sync: true);

  /// The login owner can observe this signal and require fresh personal login.
  /// This instance can never become valid again after a 401.
  Future<void> get invalidated => _invalidated.future;
  bool get isValid => !_invalidated.isCompleted;

  /// Scoped widgets subscribe and dispose their subscription independently.
  /// Check [isValid] when first attaching; this stream only emits once.
  Stream<void> get invalidations => _invalidationEvents.stream;

  void invalidate() {
    if (!isValid) return;
    _invalidated.complete();
    _invalidationEvents.add(null);
    unawaited(_invalidationEvents.close());
  }

  Uri list({String? after}) => _uri(after: after);
  Uri detail(String assignmentId) => _uri(assignmentId: assignmentId);

  Uri labels(String assignmentId) {
    final selected = detail(assignmentId);
    return selected.replace(path: '${selected.path}/labels-v1');
  }

  Uri visit(String assignmentId) {
    final selected = detail(assignmentId);
    return selected.replace(path: '${selected.path}/labels-v2');
  }

  Uri _uri({String? after, String? assignmentId}) {
    if (!isValid) throw const OrderReadException(OrderFailure.unauthorized);
    final path =
        '/api/v1/tenants/$tenantId/scheduling/companies/'
        '$companyId/mobile-orders';
    return Uri(
      path: assignmentId == null ? path : '$path/${_uuid(assignmentId)}',
      queryParameters: after == null ? null : {'after': _uuid(after)},
    );
  }
}

final class AssignedOrder {
  const AssignedOrder._(
    this.assignmentId,
    this.assignmentRevision,
    this.orderNumber,
  );
  final String assignmentId;
  final int assignmentRevision;
  final String orderNumber;

  factory AssignedOrder.fromJson(Object? raw) {
    final map = _object(raw, {
      'assignmentId',
      'assignmentRevision',
      'orderNumber',
    });
    return _summary(map);
  }
}

final class AssignedOrderPage {
  AssignedOrderPage._(List<AssignedOrder> items, this.next)
    : items = List.unmodifiable(items);
  final List<AssignedOrder> items;
  final String? next;

  factory AssignedOrderPage.fromReply(OrderHttpReply reply, {String? after}) {
    final map = _object(_body(reply), {'items', 'next'});
    final rows = map['items'];
    if (rows is! List || rows.length > assignedOrderPageSize) _invalid();
    final items = rows.map(AssignedOrder.fromJson).toList();
    // PostgreSQL uuid ordering is unsigned byte order. Canonical lowercase
    // fixed-width hex strings have exactly that lexicographic order.
    String? prior = after == null ? null : _uuid(after);
    for (final item in items) {
      if (prior != null && item.assignmentId.compareTo(prior) <= 0) _invalid();
      prior = item.assignmentId;
    }
    final next = map['next'] == null ? null : _uuid(map['next']);
    if (next != null &&
        (items.length != assignedOrderPageSize ||
            items.last.assignmentId != next ||
            next == after)) {
      _invalid();
    }
    return AssignedOrderPage._(items, next);
  }
}

final class AssignedOrderDetail {
  const AssignedOrderDetail._({
    required this.assignment,
    required this.projectRevision,
    required this.allocationRevision,
    required this.taskId,
    required this.packageId,
    required this.orderId,
    required this.siteId,
  });
  final AssignedOrder assignment;
  final int projectRevision;
  final int allocationRevision;
  final String taskId;
  final String packageId;
  final String orderId;
  final String siteId;

  factory AssignedOrderDetail.fromReply(
    OrderHttpReply reply,
    AssignedOrder expected,
  ) {
    final map = _object(_body(reply), {'projectRevision', 'assignment'});
    return _parse(map['projectRevision'], map['assignment'], expected);
  }

  static AssignedOrderDetail _parse(
    Object? projectRevision,
    Object? rawAssignment,
    AssignedOrder expected,
  ) {
    final item = _object(rawAssignment, {
      'assignmentId',
      'assignmentRevision',
      'allocationRevision',
      'taskId',
      'packageId',
      'orderId',
      'orderNumber',
      'siteId',
    });
    final assignment = _summary(item);
    if (assignment.assignmentId != expected.assignmentId ||
        assignment.assignmentRevision != expected.assignmentRevision ||
        assignment.orderNumber != expected.orderNumber) {
      _invalid();
    }
    return AssignedOrderDetail._(
      assignment: assignment,
      projectRevision: _revision(projectRevision),
      allocationRevision: _revision(item['allocationRevision']),
      taskId: _uuid(item['taskId']),
      packageId: _uuid(item['packageId']),
      orderId: _uuid(item['orderId']),
      siteId: _uuid(item['siteId']),
    );
  }
}

/// A display-only observation from the exact selected online assignment.
final class OrderDisplayLabel {
  const OrderDisplayLabel._(this.name, this.revision);
  final String name;
  final int revision;

  factory OrderDisplayLabel._fromJson(Object? raw) {
    final map = _object(raw, {'name', 'revision'});
    return OrderDisplayLabel._(
      _displayName(map['name']),
      _revision(map['revision']),
    );
  }
}

/// The additive labels-v1 response includes the unchanged exact detail, plus
/// the two authorized names. This is not a cache, offline permission or
/// evidence of any authority after the online read.
final class AssignedOrderLabels {
  const AssignedOrderLabels._(this.detail, this.customer, this.site);
  final AssignedOrderDetail detail;
  final OrderDisplayLabel customer;
  final OrderDisplayLabel site;

  factory AssignedOrderLabels.fromReply(
    OrderHttpReply reply,
    AssignedOrder expected,
  ) {
    final map = _object(_body(reply), {
      'schemaVersion',
      'projectRevision',
      'assignment',
      'customer',
      'site',
    });
    if (map['schemaVersion'] is! int || map['schemaVersion'] != 1) {
      _invalid();
    }
    return AssignedOrderLabels._parse(map, expected);
  }

  static AssignedOrderLabels _parse(
    Map<String, dynamic> map,
    AssignedOrder expected,
  ) {
    return AssignedOrderLabels._(
      AssignedOrderDetail._parse(
        map['projectRevision'],
        map['assignment'],
        expected,
      ),
      OrderDisplayLabel._fromJson(map['customer']),
      OrderDisplayLabel._fromJson(map['site']),
    );
  }
}

/// labels-v2 is one online observation. Never retrieve or cache starts for a page.
final class AssignedOrderVisit {
  const AssignedOrderVisit._(this.labels, this.startLabel);

  final AssignedOrderLabels labels;
  final String startLabel;

  factory AssignedOrderVisit.fromReply(
    OrderHttpReply reply,
    AssignedOrder expected,
  ) {
    final map = _object(_body(reply), {
      'schemaVersion',
      'projectRevision',
      'assignment',
      'customer',
      'site',
      'visitStart',
    });
    if (map['schemaVersion'] is! int || map['schemaVersion'] != 2) {
      _invalid();
    }
    return AssignedOrderVisit._(
      AssignedOrderLabels._parse(map, expected),
      _visitLabel(map['visitStart']),
    );
  }
}

// The server converts the bound UTC instant with Europe/Berlin. Preserve the
// wire offset and wall clock. Never call toLocal() or let DateTime normalize a
// bad date. A changed transition rule requires review, never a guessed offset.
final _visitPattern = RegExp(
  r'^(2[01][0-9]{2})-([0-9]{2})-([0-9]{2})T([0-9]{2}):([0-9]{2}):00\+(0[12]):00$',
);

String _visitLabel(Object? raw) {
  if (raw is! String || raw.length != 25) _invalid();
  final match = _visitPattern.firstMatch(raw);
  if (match == null) _invalid();
  int part(int index) => int.parse(match[index]!);
  final year = part(1), month = part(2), day = part(3);
  final hour = part(4), minute = part(5), offset = part(6);
  final wall = DateTime.utc(year, month, day, hour, minute);
  if (wall.year != year ||
      wall.month != month ||
      wall.day != day ||
      wall.hour != hour ||
      wall.minute != minute) {
    _invalid();
  }
  final instant = wall.subtract(Duration(hours: offset));
  // Current Berlin rules in the supported planning range. Check the instant
  // so that both autumn offsets survive, and the spring gap fails closed.
  DateTime transition(int month) {
    final last = DateTime.utc(year, month + 1, 0, 1);
    return last.subtract(Duration(days: last.weekday % 7));
  }

  final summer =
      !instant.isBefore(transition(3)) && instant.isBefore(transition(10));
  if (offset != (summer ? 2 : 1)) _invalid();
  return 'Geplanter Besuch · ${match[3]}.${match[2]}.${match[1]} '
      'um ${match[4]}:${match[5]} Uhr (Berlin, UTC+${match[6]}:00)';
}

// Match the server's UTF-16 bound, Unicode WhiteSpace and C0/C1 control
// restriction without trimming, normalizing or otherwise changing a name.
String _displayName(Object? value) {
  if (value is! String || value.isEmpty || value.length > 160) _invalid();
  final units = value.codeUnits;
  if (units.every(_labelWhitespace)) _invalid();
  for (var index = 0; index < units.length; index++) {
    final unit = units[index];
    if (unit <= 0x1f || (unit >= 0x7f && unit <= 0x9f)) _invalid();
    if (unit >= 0xd800 && unit <= 0xdbff) {
      if (++index >= units.length ||
          units[index] < 0xdc00 ||
          units[index] > 0xdfff) {
        _invalid();
      }
    } else if (unit >= 0xdc00 && unit <= 0xdfff) {
      _invalid();
    }
  }
  return value;
}

bool _labelWhitespace(int unit) =>
    (unit >= 0x09 && unit <= 0x0d) ||
    unit == 0x20 ||
    unit == 0x85 ||
    unit == 0xa0 ||
    unit == 0x1680 ||
    (unit >= 0x2000 && unit <= 0x200a) ||
    unit == 0x2028 ||
    unit == 0x2029 ||
    unit == 0x202f ||
    unit == 0x205f ||
    unit == 0x3000;

enum OrderFailure { unauthorized, forbidden, notFound, unavailable, invalid }

final class OrderReadException implements Exception {
  const OrderReadException(this.failure);
  final OrderFailure failure;
}

Never _invalid() => throw const OrderReadException(OrderFailure.invalid);

Object? _body(OrderHttpReply reply) {
  switch (reply.status) {
    case 401:
      throw const OrderReadException(OrderFailure.unauthorized);
    case 403:
      throw const OrderReadException(OrderFailure.forbidden);
    case 404:
      throw const OrderReadException(OrderFailure.notFound);
    case 200:
      break;
    default:
      throw const OrderReadException(OrderFailure.unavailable);
  }
  validateMobileJsonMime(reply.mime);
  if (reply.body.length > assignedOrderBodyLimit) _invalid();
  try {
    if (utf8.encode(reply.body).length > assignedOrderBodyLimit) _invalid();
    return _StrictJson(reply.body).read();
  } on FormatException {
    _invalid();
  }
}

/// Strict raw Content-Type only; do not normalize it via ContentType.toString
/// before checking duplicate/ambiguous parameters.
void validateMobileJsonMime(String mime) {
  if (mime.length > 128 ||
      mime.contains(',') ||
      mime.indexOf(';') != mime.lastIndexOf(';')) {
    _invalid();
  }
  try {
    final type = ContentType.parse(mime);
    if (type.mimeType.toLowerCase() != 'application/json' ||
        (mime.contains(';') && type.parameters.length != 1) ||
        type.parameters.keys.any((key) => key.toLowerCase() != 'charset') ||
        (type.charset != null && type.charset!.toLowerCase() != 'utf-8')) {
      _invalid();
    }
  } on FormatException {
    _invalid();
  }
}

Map<String, dynamic> _object(Object? raw, Set<String> keys) {
  if (raw is! Map<String, dynamic> ||
      raw.length != keys.length ||
      !keys.every(raw.containsKey)) {
    _invalid();
  }
  return raw;
}

// Canonical lower-case UUIDs, never arbitrary URI path fragments.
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

int _revision(Object? value) {
  if (value is! int || value <= 0) _invalid();
  return value;
}

AssignedOrder _summary(Map<String, dynamic> item) {
  final number = item['orderNumber'];
  if (number is! String ||
      number.isEmpty ||
      number.length > 32 ||
      !_asciiAlnum(number.codeUnitAt(0)) ||
      number.codeUnits.any(
        (r) => !_asciiAlnum(r) && r != 46 && r != 45 && r != 95,
      )) {
    _invalid();
  }
  return AssignedOrder._(
    _uuid(item['assignmentId']),
    _revision(item['assignmentRevision']),
    number,
  );
}

// Mirrors Projects OrderNumbers.ValidNumber; no Unicode confusables or
// invisible separators are valid order numbers in this v1 contract.
bool _asciiAlnum(int value) =>
    (value >= 48 && value <= 57) ||
    (value >= 65 && value <= 90) ||
    (value >= 97 && value <= 122);

/// The same checked JSON contract is used by mobile personal login and
/// context selection. Callers must bound decoded bytes before invoking it.
Object? decodeStrictMobileJson(String source) => _StrictJson(source).read();

/// Bounded structural JSON reader: Dart's default decoder collapses duplicate
/// object names. Decode individual string/primitive tokens with the standard
/// JSON codec, while parsing structure here to reject decoded duplicate names
/// (even different escape spellings) before any DTO validation.
final class _StrictJson {
  _StrictJson(this.source);
  final String source;
  int _position = 0;
  static const _maxDepth = 5;

  Object? read() {
    final result = _value(0);
    _space();
    if (_position != source.length) _invalid();
    return result;
  }

  int get _peek =>
      _position < source.length ? source.codeUnitAt(_position) : -1;
  bool _take(int token) {
    if (_peek != token) return false;
    _position++;
    return true;
  }

  void _expect(int token) {
    if (!_take(token)) _invalid();
  }

  void _space() {
    while (_peek == 32 || _peek == 9 || _peek == 10 || _peek == 13) {
      _position++;
    }
  }

  Object? _value(int depth) {
    if (depth > _maxDepth) _invalid();
    _space();
    if (_take(123)) {
      // {
      final result = <String, dynamic>{};
      _space();
      if (_take(125)) return result;
      while (true) {
        _space();
        final name = _string();
        if (result.containsKey(name)) _invalid();
        _space();
        _expect(58);
        result[name] = _value(depth + 1);
        _space();
        if (_take(125)) return result;
        _expect(44);
      }
    }
    if (_take(91)) {
      // [
      final result = <Object?>[];
      _space();
      if (_take(93)) return result;
      while (true) {
        result.add(_value(depth + 1));
        _space();
        if (_take(93)) return result;
        _expect(44);
      }
    }
    if (_peek == 34) return _string();

    final start = _position;
    while (_peek >= 0 &&
        _peek != 32 &&
        _peek != 9 &&
        _peek != 10 &&
        _peek != 13 &&
        _peek != 44 &&
        _peek != 125 &&
        _peek != 93) {
      // Only JSON primitive literals may enter this token parser; this also
      // forbids recursing through a malformed unbounded opening delimiter.
      final unit = _peek;
      if (!(unit >= 48 && unit <= 57 ||
          unit >= 97 && unit <= 122 ||
          unit == 45 ||
          unit == 43 ||
          unit == 46 ||
          unit == 69)) {
        _invalid();
      }
      _position++;
      if (_position - start > 64) _invalid();
    }
    if (_position == start) _invalid();
    return jsonDecode(source.substring(start, _position));
  }

  String _string() {
    final start = _position;
    _expect(34);
    while (_peek >= 0) {
      if (_take(34)) {
        return jsonDecode(source.substring(start, _position)) as String;
      }
      if (_take(92)) {
        if (_peek < 0) _invalid();
        _position++;
      } else {
        _position++;
      }
    }
    _invalid();
  }
}
