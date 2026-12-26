import 'dart:convert';

import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter_test/flutter_test.dart';

import 'assigned_orders_test.dart'
    show NeverTransport, failsWith, id, jsonReply, labelsJson, summary;

Map<String, Object> visitJson(
  int value, {
  int revision = 1,
  String number = 'A-01',
  String customer = 'Nordhafen GmbH',
  String site = 'Heizraum West',
  String start = '2031-02-03T08:00:00+01:00',
}) => {
  ...labelsJson(
    value,
    revision: revision,
    number: number,
    customer: customer,
    site: site,
  ),
  'schemaVersion': 2,
  'visitStart': start,
};

OrderHttpReply orderVisit(
  int value, {
  String number = 'A-01',
  String customer = 'Nordhafen GmbH',
  String site = 'Heizraum West',
  String start = '2031-02-03T08:00:00+01:00',
}) => jsonReply(
  visitJson(
    value,
    number: number,
    customer: customer,
    site: site,
    start: start,
  ),
);

void main() {
  final selected = AssignedOrder.fromJson(summary(3));
  AssignedOrderVisit parse(OrderHttpReply reply) =>
      AssignedOrderVisit.fromReply(reply, selected);

  test('only the selected canonical ID builds a queryless personal visit', () {
    final active = AssignedOrderSession(
      tenantId: id(1),
      companyId: id(2),
      transport: NeverTransport(),
    );
    final target = active.visit(id(3));
    expect(
      target.toString(),
      '/api/v1/tenants/${id(1)}/scheduling/companies/${id(2)}/mobile-orders/${id(3)}/labels-v2',
    );
    expect(target.hasQuery, isFalse);
    expect(
      () => active.visit('${id(3)}/extra'),
      failsWith(OrderFailure.invalid),
    );
    active.invalidate();
    expect(() => active.visit(id(3)), failsWith(OrderFailure.unauthorized));
  });

  test('keeps the original Berlin wall clock and both repeated offsets', () {
    for (final entry in {
      '2000-01-01T00:00:00+01:00':
          '01.01.2000 um 00:00 Uhr (Berlin, UTC+01:00)',
      '2032-02-29T08:05:00+01:00':
          '29.02.2032 um 08:05 Uhr (Berlin, UTC+01:00)',
      '2031-03-30T01:59:00+01:00':
          '30.03.2031 um 01:59 Uhr (Berlin, UTC+01:00)',
      '2031-03-30T03:00:00+02:00':
          '30.03.2031 um 03:00 Uhr (Berlin, UTC+02:00)',
      '2031-10-26T02:30:00+02:00':
          '26.10.2031 um 02:30 Uhr (Berlin, UTC+02:00)',
      '2031-10-26T02:30:00+01:00':
          '26.10.2031 um 02:30 Uhr (Berlin, UTC+01:00)',
      '2199-12-31T23:59:00+01:00':
          '31.12.2199 um 23:59 Uhr (Berlin, UTC+01:00)',
    }.entries) {
      final result = parse(orderVisit(3, start: entry.key));
      expect(result.startLabel, 'Geplanter Besuch · ${entry.value}');
      expect(
        result.labels.detail.assignment.assignmentId,
        selected.assignmentId,
      );
      expect(result.labels.detail.allocationRevision, 2);
      expect(result.labels.customer.name, 'Nordhafen GmbH');
      expect(result.labels.site.name, 'Heizraum West');
    }
  });

  test('no inferred, normalized, fractional or inconsistent local time', () {
    for (final raw in <Object?>[
      null,
      1,
      {},
      [],
      '',
      '2031-02-03',
      '2031-02-03T08:00:00Z',
      '1999-12-31T23:59:00+01:00',
      '2200-01-01T00:00:00+01:00',
      '2031-00-01T08:00:00+01:00',
      '2031-13-01T08:00:00+01:00',
      '2100-02-29T08:00:00+01:00',
      '2031-02-00T08:00:00+01:00',
      '2031-02-03T24:00:00+01:00',
      '2031-02-03T08:60:00+01:00',
      '2031-02-03T08:00:01+01:00',
      '2031-02-03T08:00:00.000+01:00',
      '2031-02-03T08:00:00+01:30',
      '2031-02-03T08:00:00-01:00',
      '2031-02-03T08:00:00+02:00',
      '2031-06-03T08:00:00+01:00',
      '2031-03-30T02:30:00+01:00',
      '2031-03-30T02:30:00+02:00',
      '2031-10-26T01:59:00+01:00',
      '2031-10-26T03:00:00+02:00',
      '2031-02-03 08:00:00+01:00',
      '2031-02-03T08:00:00+01:00\n',
    ]) {
      expect(
        () => parse(jsonReply({...visitJson(3), 'visitStart': raw})),
        failsWith(OrderFailure.invalid),
      );
    }
  });

  test('strict selection, version, names, revisions and unique fields', () {
    final json = visitJson(3);
    for (final body in [
      labelsJson(3),
      {...json}..remove('visitStart'),
      {...json, 'schemaVersion': 1},
      {...json, 'schemaVersion': 2.0},
      {...json, 'appointment': 'extra'},
      {...json, 'projectRevision': 0},
      {
        ...json,
        'assignment': {...(json['assignment'] as Map), 'allocationRevision': 0},
      },
      visitJson(4),
      visitJson(3, revision: 2),
      visitJson(3, number: 'B-1'),
      visitJson(3, customer: ''),
      visitJson(3, site: '\n'),
    ]) {
      expect(() => parse(jsonReply(body)), failsWith(OrderFailure.invalid));
    }
    final duplicate = jsonEncode(json)
        .replaceFirst('{', r'{"visitSt\u0061rt":null,');
    expect(
      () => parse(OrderHttpReply(200, 'application/json', duplicate)),
      failsWith(OrderFailure.invalid),
    );
    expect(
      () => AssignedOrderLabels.fromReply(orderVisit(3), selected),
      failsWith(OrderFailure.invalid),
    );
  });
}
