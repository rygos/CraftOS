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
Map<String, Object> detailJson(
  int value, {
  int revision = 1,
  String number = 'A-01',
}) => {
  'projectRevision': 7,
  'assignment': {
    ...summary(value, revision: revision, number: number),
    'allocationRevision': 2,
    'taskId': id(100),
    'packageId': id(101),
    'orderId': id(102),
    'siteId': id(103),
  },
};
OrderHttpReply detail(int value, {int revision = 1, String number = 'A-01'}) =>
    jsonReply(detailJson(value, revision: revision, number: number));

Map<String, Object> labelsJson(
  int value, {
  int revision = 1,
  String number = 'A-01',
  String customer = 'Nordhafen GmbH',
  String site = 'Heizraum West',
}) => {
  'schemaVersion': 1,
  ...detailJson(value, revision: revision, number: number),
  'customer': {'name': customer, 'revision': 8},
  'site': {'name': site, 'revision': 9},
};
OrderHttpReply orderLabels(
  int value, {
  int revision = 1,
  String number = 'A-01',
  String customer = 'Nordhafen GmbH',
  String site = 'Heizraum West',
}) => jsonReply(
  labelsJson(
    value,
    revision: revision,
    number: number,
    customer: customer,
    site: site,
  ),
);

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
    expect(
      session.labels(id(3)).toString(),
      '/api/v1/tenants/${id(1)}/scheduling/companies/${id(2)}/mobile-orders/${id(3)}/labels-v1',
    );
    expect(session.labels(id(3)).hasQuery, isFalse);
    expect(() => session.labels('../another'), failsWith(OrderFailure.invalid));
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
    'UUID ordering is strictly increasing across page boundary and within page',
    () {
      for (final (rows, after) in [
        ([summary(8), summary(7)], null),
        ([summary(7), summary(8)], id(9)),
        ([summary(10), summary(8)], id(9)),
        ([summary(7)], '../invalid'),
      ]) {
        expect(
          () => AssignedOrderPage.fromReply(page(rows), after: after),
          failsWith(OrderFailure.invalid),
        );
      }
      final high = {
        ...summary(1),
        'assignmentId': 'a0000000-0000-4000-8000-000000000001',
      };
      final low = {
        ...summary(2),
        'assignmentId': '9fffffff-0000-4000-8000-000000000001',
      };
      expect(
        AssignedOrderPage.fromReply(page([low, high])).items,
        hasLength(2),
      );
      expect(
        () => AssignedOrderPage.fromReply(page([high, low])),
        failsWith(OrderFailure.invalid),
      );
    },
  );

  test('orderNumber matches the ASCII Projects contract', () {
    for (final value in ['-A', '_A', '.A', 'A B', 'Ä-1', 'A/1', 'A\u200b1']) {
      expect(
        () => AssignedOrderPage.fromReply(page([summary(1, number: value)])),
        failsWith(OrderFailure.invalid),
      );
    }
    for (final value in ['A', '9', 'a-01._Z', 'A' * 32]) {
      expect(
        AssignedOrderPage.fromReply(page([summary(1, number: value)]))
            .items
            .single
            .orderNumber,
        value,
      );
    }
  });

  test('bounded structural reader rejects duplicate decoded keys and malformed depth', () {
    final rawRow = jsonEncode(summary(3));
    final nestedDuplicate = rawRow.replaceFirst(
      '"orderNumber"',
      '"orderNumber":"NEW","orderNumber"',
    );
    final escapedDuplicate = rawRow.replaceFirst(
      '"orderNumber"',
      r'"orderNumber":"NEW","order\u004eumber"',
    );
    for (final raw in [
      '{"items":[],"items":[],"next":null}',
      r'{"items":[],"it\u0065ms":[],"next":null}',
      '{"items":[$nestedDuplicate],"next":null}',
      '{"items":[$escapedDuplicate],"next":null}',
      '{"items":[[[[[[[[]]]]]]]],"next":null}',
      '{"items":[],"next":null,}',
      '{"items":[],"next":null}{"items":[],"next":null}',
      '{"items":[{"assignmentId":"${id(3)}","assignmentRevision":1.0,"orderNumber":"A"}],"next":null}',
    ]) {
      expect(
        () => AssignedOrderPage.fromReply(
          OrderHttpReply(200, 'application/json', raw),
        ),
        failsWith(OrderFailure.invalid),
      );
    }
    final validEscaped = rawRow.replaceFirst(
      '"orderNumber"',
      r'"order\u004eumber"',
    );
    expect(
      AssignedOrderPage.fromReply(
        OrderHttpReply(
          200,
          'application/json',
          '{"items":[$validEscaped],"next":null}',
        ),
      ).items.single.orderNumber,
      'A-01',
    );
  });

  test('normalizes JSON MIME with optional UTF-8 charset only', () {
    for (final mime in [
      'application/json',
      'application/json;charset=utf-8',
      'Application/JSON; Charset="UTF-8"',
    ]) {
      expect(
        AssignedOrderPage.fromReply(
          OrderHttpReply(200, mime, '{"items":[],"next":null}'),
        ).items,
        isEmpty,
      );
    }
    for (final mime in [
      'text/html',
      'application/json;charset=iso-8859-1',
      'application/json;other=bad',
      'application/json;charset=iso-8859-1;charset=utf-8',
      'application/json;',
      'not mime',
    ]) {
      expect(
        () => AssignedOrderPage.fromReply(
          OrderHttpReply(200, mime, '{"items":[],"next":null}'),
        ),
        failsWith(OrderFailure.invalid),
      );
    }
  });

  test('401 invalidation permanently seals personal session and signals login owner', () async {
    final active = AssignedOrderSession(
      tenantId: id(1),
      companyId: id(2),
      transport: NeverTransport(),
    );
    expect(active.isValid, isTrue);
    var notifications = 0;
    final subscription = active.invalidations.listen((_) => notifications++);
    active.invalidate();
    active.invalidate();
    await active.invalidated;
    expect(active.isValid, isFalse);
    expect(notifications, 1);
    await subscription.cancel();
    expect(() => active.list(), failsWith(OrderFailure.unauthorized));
    expect(() => active.detail(id(3)), failsWith(OrderFailure.unauthorized));
    expect(() => active.labels(id(3)), failsWith(OrderFailure.unauthorized));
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

  test('labels v1 retains exact legacy detail and unmodified Unicode names', () {
    final selected = AssignedOrder.fromJson(summary(3));
    final result = AssignedOrderLabels.fromReply(
      orderLabels(3, customer: ' Ämter Nord ', site: '🏠' * 80),
      selected,
    );
    expect(result.detail.assignment.assignmentId, id(3));
    expect(result.detail.assignment.assignmentRevision, 1);
    expect(result.detail.assignment.orderNumber, 'A-01');
    expect(result.detail.projectRevision, 7);
    expect(result.detail.allocationRevision, 2);
    expect(result.detail.taskId, id(100));
    expect(result.detail.packageId, id(101));
    expect(result.detail.orderId, id(102));
    expect(result.detail.siteId, id(103));
    expect(result.customer.name, ' Ämter Nord ');
    expect(result.customer.revision, 8);
    expect(result.site.name.length, 160);
    expect(result.site.name, '🏠' * 80);
    expect(result.site.revision, 9);
  });

  test('labels v1 rejects foreign, stale or incomplete exact assignment', () {
    final selected = AssignedOrder.fromJson(summary(3));
    final raw = labelsJson(3);
    final assignment = raw['assignment']! as Map<String, Object>;
    for (final reply in [
      orderLabels(4),
      orderLabels(3, revision: 2),
      orderLabels(3, number: 'B-01'),
      detail(3),
      jsonReply({...raw, 'schemaVersion': 2}),
      jsonReply({...raw, 'schemaVersion': 1.0}),
      jsonReply({...raw, 'projectRevision': 0}),
      jsonReply({...raw, 'tenantId': id(1)}),
      jsonReply({...raw, 'assignment': {...assignment, 'siteId': 'bad'}}),
      jsonReply({
        ...raw,
        'assignment': {...assignment, 'allocationRevision': 0},
      }),
      jsonReply({...raw, 'assignment': summary(3)}),
      jsonReply({...raw, 'assignment': {...assignment, 'address': 'forbidden'}}),
      jsonReply({...raw}..remove('site')),
    ]) {
      expect(
        () => AssignedOrderLabels.fromReply(reply, selected),
        failsWith(OrderFailure.invalid),
      );
    }
    expect(
      () => AssignedOrderDetail.fromReply(orderLabels(3), selected),
      failsWith(OrderFailure.invalid),
    );
  });

  test('both labels require bounded valid Unicode, exact keys and revisions', () {
    final selected = AssignedOrder.fromJson(summary(3));
    final raw = labelsJson(3);
    for (final key in ['customer', 'site']) {
      for (final invalid in [
        null,
        'untyped',
        {'name': 'Name'},
        {'name': 'Name', 'revision': 0},
        {'name': 'Name', 'revision': -1},
        {'name': 'Name', 'revision': 1.0},
        {'name': 'Name', 'revision': '1'},
        {'name': 'Name', 'revision': 1, 'address': 'secret'},
        {'name': 'Name', 'revision': 1, 'id': id(1)},
        {'name': 7, 'revision': 1},
        {'name': '', 'revision': 1},
        {'name': ' 　 ', 'revision': 1},
        {'name': 'x' * 161, 'revision': 1},
        {'name': '🏠' * 81, 'revision': 1},
        {'name': 'Name\n', 'revision': 1},
        {'name': 'Name\u007f', 'revision': 1},
        {'name': 'Name\u0085', 'revision': 1},
      ]) {
        expect(
          () => AssignedOrderLabels.fromReply(
            jsonReply({...raw, key: invalid}),
            selected,
          ),
          failsWith(OrderFailure.invalid),
        );
      }
    }
    final encoded = jsonEncode(raw);
    for (final body in [
      encoded.replaceFirst('"Nordhafen GmbH"', r'"\ud800"'),
      encoded.replaceFirst('"Heizraum West"', r'"\udc00"'),
      encoded.replaceFirst('"name":', '"name":"duplicate","name":'),
      encoded.replaceFirst('"name":', r'"name":"duplicate","na\u006de":'),
      encoded.replaceFirst('"schemaVersion":', '"schemaVersion":1,"schemaVersion":'),
    ]) {
      expect(
        () => AssignedOrderLabels.fromReply(
          OrderHttpReply(200, 'application/json', body),
          selected,
        ),
        failsWith(OrderFailure.invalid),
      );
    }
  });

  test('labels errors are neutral and no alternate detail is accepted', () {
    final selected = AssignedOrder.fromJson(summary(3));
    for (final (status, failure) in [
      (401, OrderFailure.unauthorized),
      (403, OrderFailure.forbidden),
      (404, OrderFailure.notFound),
      (302, OrderFailure.unavailable),
      (500, OrderFailure.unavailable),
    ]) {
      expect(
        () => AssignedOrderLabels.fromReply(
          OrderHttpReply(status, 'text/plain', 'secret'),
          selected,
        ),
        failsWith(failure),
      );
    }
  });

  test('cancellation is observable and idempotent', () async {
    final request = OrderRequest();
    expect(request.isCancelled, isFalse);
    request.cancel();
    request.cancel();
    await request.cancelled;
    expect(request.isCancelled, isTrue);
  });
}
