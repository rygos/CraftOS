import 'dart:async';
import 'dart:convert';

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

  Uri list({String? after}) => _uri(after: after);
  Uri detail(String assignmentId) => _uri(assignmentId: assignmentId);

  Uri _uri({String? after, String? assignmentId}) {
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
    final ids = items.map((item) => item.assignmentId).toSet();
    if (ids.length != items.length || ids.contains(after)) _invalid();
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
    final item = _object(map['assignment'], {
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
      projectRevision: _revision(map['projectRevision']),
      allocationRevision: _revision(item['allocationRevision']),
      taskId: _uuid(item['taskId']),
      packageId: _uuid(item['packageId']),
      orderId: _uuid(item['orderId']),
      siteId: _uuid(item['siteId']),
    );
  }
}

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
  if (reply.mime != 'application/json' ||
      reply.body.length > assignedOrderBodyLimit)
    _invalid();
  try {
    if (utf8.encode(reply.body).length > assignedOrderBodyLimit) _invalid();
    return jsonDecode(reply.body);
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
      number.trim() != number ||
      number.runes.any((r) => r < 32 || (r >= 127 && r <= 159))) {
    _invalid();
  }
  return AssignedOrder._(
    _uuid(item['assignmentId']),
    _revision(item['assignmentRevision']),
    number,
  );
}
