import 'dart:convert';

import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter_test/flutter_test.dart';

String id(int value) =>
    '00000000-0000-4000-8000-${value.toString().padLeft(12, '0')}';

Map<String, Object> summary(
  int value, {
  String number = 'A-01',
  int revision = 1,
}) => {
  'assignmentId': id(value),
  'assignmentRevision': revision,
  'orderNumber': number,
};

OrderHttpReply jsonReply(Object? value) =>
    OrderHttpReply(200, 'application/json', jsonEncode(value));
OrderHttpReply page(List<Map<String, Object>> rows, {String? next}) =>
    jsonReply({'items': rows, 'next': next});
OrderHttpReply detail(int value, {int revision = 1, String number = 'A-01'}) =>
    jsonReply({
      'projectRevision': 7,
      'assignment': {
        ...summary(value, revision: revision, number: number),
        'allocationRevision': 2,
        'taskId': id(100),
        'packageId': id(101),
        'orderId': id(102),
        'siteId': id(103),
      },
    });

class NeverTransport implements AssignedOrderTransport {
  @override
  Future<OrderHttpReply> get(Uri path, OrderRequest request) =>
      throw StateError('must not call transport');
}

Matcher failsWith(OrderFailure failure) => throwsA(
  isA<OrderReadException>().having((e) => e.failure, 'failure', failure),
);

void main() {
  test('constructs only relative personal-session routes and cursor', () {
    final session = AssignedOrderSession(
      tenantId: id(1),
      companyId: id(2),
      transport: NeverTransport(),
    );
    expect(
      session.list().toString(),
      '/api/v1/tenants/${id(1)}/scheduling/companies/${id(2)}/mobile-orders',
    );
    expect(session.list(after: id(3)).queryParameters, {'after': id(3)});
    expect(session.detail(id(3)).path, endsWith('/mobile-orders/${id(3)}'));
    expect(session.list().hasAuthority, isFalse);
    expect(() => session.detail('../another'), failsWith(OrderFailure.invalid));
    expect(
      () => session.list(after: 'https://other.invalid'),
      failsWith(OrderFailure.invalid),
    );
    expect(
      () => AssignedOrderSession(
        tenantId: id(1),
        companyId: 'bad',
        transport: NeverTransport(),
      ),
      failsWith(OrderFailure.invalid),
    );
  });

  test(
    'exact 25-row page, opaque cursor, distinct assignments to same order',
    () {
      final rows = List.generate(25, (i) => summary(i + 1));
      final result = AssignedOrderPage.fromReply(page(rows, next: id(25)));
      expect(result.items, hasLength(25));
      expect(
        result.items.map((row) => row.assignmentId).toSet(),
        hasLength(25),
      );
      expect(result.items.every((row) => row.orderNumber == 'A-01'), isTrue);
      expect(result.next, id(25));
      expect(() => result.items.clear(), throwsUnsupportedError);
      final finalPage = AssignedOrderPage.fromReply(
        page([summary(26)]),
        after: id(25),
      );
      expect(finalPage.next, isNull);
      expect(AssignedOrderPage.fromReply(page([])).items, isEmpty);
    },
  );

  test('rejects duplicate, excessive, malformed, hidden extra fields and stale cursor', () {
    final malformed = [
      page([summary(1), summary(1)]),
      page(List.generate(26, (i) => summary(i + 1))),
      page([], next: id(1)),
      page([summary(1)], next: id(1)),
      page(List.generate(25, (i) => summary(i + 1)), next: id(24)),
      page([summary(1, revision: 0)]),
      page([summary(1, number: 'bad\n')]),
      page([summary(1, number: 'x' * 33)]),
      jsonReply({
        'items': [summary(1)],
        'next': null,
        'total': 999,
      }),
      page([
        {...summary(1), 'address': 'do not disclose'},
      ]),
      const OrderHttpReply(200, 'text/html', 'not json'),
      const OrderHttpReply(200, 'application/json', '{'),
      OrderHttpReply(
        200,
        'application/json',
        ' ' * (assignedOrderBodyLimit + 1),
      ),
    ];
    for (final reply in malformed) {
      expect(
        () => AssignedOrderPage.fromReply(reply),
        failsWith(OrderFailure.invalid),
      );
    }
    expect(
      () => AssignedOrderPage.fromReply(page([summary(25)]), after: id(25)),
      failsWith(OrderFailure.invalid),
    );
  });

  test(
    'detail is bound to the exact listed assignment, revision and number',
    () {
      final selection = AssignedOrderPage.fromReply(page([summary(3)]))
          .items
          .single;
      final result = AssignedOrderDetail.fromReply(detail(3), selection);
      expect(result.assignment.assignmentId, id(3));
      expect(result.projectRevision, 7);
      expect(result.allocationRevision, 2);
      expect(result.taskId, id(100));
      expect(result.packageId, id(101));
      expect(result.orderId, id(102));
      expect(result.siteId, id(103));
      for (final reply in [
        detail(4),
        detail(3, revision: 2),
        detail(3, number: 'B-01'),
        jsonReply({'projectRevision': 7, 'assignment': summary(3)}),
      ]) {
        expect(
          () => AssignedOrderDetail.fromReply(reply, selection),
          failsWith(OrderFailure.invalid),
        );
      }
    },
  );

  test(
    'HTTP failures remain neutral without inspecting server-supplied body',
    () {
      for (final (status, failure) in [
        (401, OrderFailure.unauthorized),
        (403, OrderFailure.forbidden),
        (404, OrderFailure.notFound),
        (302, OrderFailure.unavailable),
        (500, OrderFailure.unavailable),
      ]) {
        expect(
          () => AssignedOrderPage.fromReply(
            OrderHttpReply(status, 'text/plain', 'secret'),
          ),
          failsWith(failure),
        );
      }
    },
  );

  test('cancellation is observable and idempotent', () async {
    final request = OrderRequest();
    expect(request.isCancelled, isFalse);
    request.cancel();
    request.cancel();
    await request.cancelled;
    expect(request.isCancelled, isTrue);
  });
}
