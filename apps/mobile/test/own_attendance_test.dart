import 'dart:convert';

import 'package:craftos_mobile/offline/own_attendance.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter_test/flutter_test.dart';

String id(int n) => '00000000-0000-4000-8000-${n.toString().padLeft(12, '0')}';
final scope = (
  profile: (tenant: id(1), company: id(2), user: id(3), device: id(5)),
  membership: id(4),
);
final start = AttendanceInstant.parseExact('2026-12-01T10:00:00.123456Z');
final mid = AttendanceInstant.parseExact('2026-12-01T10:05:00.123456Z');
final end = AttendanceInstant.parseExact('2026-12-01T10:10:00.654321Z');
final captured = AttendanceInstant.parseExact('2026-12-01T10:10:01.000001Z');
OwnAttendanceOperation operation({
  String? operationId,
  int revision = 2,
  List<AttendanceInterval>? intervals,
  AttendanceInstant? capture,
}) => OwnAttendanceOperation(
  scope: scope,
  operationId: operationId ?? id(6),
  captureRevision: revision,
  capturedAt: capture ?? captured,
  start: start,
  end: end,
  intervals:
      intervals ??
      [
        AttendanceInterval(AttendanceKind.work, start, mid),
        AttendanceInterval(AttendanceKind.pause, mid, end),
      ],
);
AttendanceCaptureBinding binding({
  String origin = 'https://synthetic.invalid',
  OwnAttendanceOperation? op,
}) => AttendanceCaptureBinding(
  operation: op ?? operation(),
  origin: origin,
  captureSession: id(7),
  captureRequest: id(9),
  issued: AttendanceInstant.parseExact('2026-12-01T09:00:00.000000Z'),
  expires: AttendanceInstant.parseExact('2026-12-02T09:00:00.000000Z'),
);
Map<String, Object?> receipt(
  AttendanceCaptureBinding capture, {
  bool conflict = false,
}) => {
  'tenantId': id(1),
  'companyId': id(2),
  'userId': id(3),
  'membershipId': id(4),
  'deviceId': id(5),
  'operationId': capture.operation.operationId,
  'captureRevision': capture.operation.captureRevision,
  'digest': capture.operation.digest,
  'state': conflict ? 'conflict' : 'applied',
  'version': conflict ? 0 : 1,
  'timesheetId': conflict ? null : id(10),
};
OrderHttpReply reply(
  AttendanceCaptureBinding capture, {
  bool conflict = false,
  int status = 201,
}) => OrderHttpReply(
  status,
  'application/json',
  jsonEncode(receipt(capture, conflict: conflict)),
);
void main() {
  test('100ns server golden vector, microsecond precision, UTC only and immutable order', () {
    final op = operation();
    expect(
      op.digest,
      '67306E3986CF9C6D102B337ADAE014EDF506E230D0D98A80D6FAB891D0C8B62F',
    );
    expect(start.ticks.toString(), '639317160001234560');
    expect(
      AttendanceInstant.parseExact('2026-12-01T10:00:00.1234560Z').ticks,
      start.ticks,
    );
    expect(AttendanceInstant.utc(DateTime.utc(1)).ticks, BigInt.zero);
    expect(
      AttendanceInstant.parseExact('2026-12-01T10:00:00Z').wire,
      '2026-12-01T10:00:00.000000Z',
    );
    expect(
      AttendanceInstant.parseExact('2026-12-01T10:00:00.12Z').wire,
      '2026-12-01T10:00:00.120000Z',
    );
    for (final invalid in [
      '2026-12-01T10:00:00.1234561Z',
      '2026-12-01T10:00:00.123456Z\n',
      '2026-12-01T10:00:00.123456+01:00',
      '2026-02-31T10:00:00.000000Z',
      '0000-01-01T00:00:00.000000Z',
    ]) {
      expect(
        () => AttendanceInstant.parseExact(invalid),
        throwsFormatException,
      );
    }
    expect(
      () => AttendanceInstant.utc(DateTime(2026, 1, 1)),
      throwsFormatException,
    );
    expect(() => operation(revision: 0), throwsFormatException);
    expect(() => operation(capture: mid), throwsFormatException);
    expect(
      () => operation(
        intervals: [
          AttendanceInterval(AttendanceKind.work, mid, end),
          AttendanceInterval(AttendanceKind.travel, start, mid),
        ],
      ),
      throwsFormatException,
    );
    expect(() => operation(intervals: []), throwsFormatException);
    expect(
      () => operation(
        intervals: List.filled(
          129,
          AttendanceInterval(AttendanceKind.work, start, mid),
        ),
      ),
      throwsFormatException,
    );
    expect(() => op.intervals.clear(), throwsUnsupportedError);
    expect(op.canonical.endsWith('\n'), false);
  });
  test('exact capture grant and receipt; applied vs terminal conflict never generic 409', () {
    final b = binding();
    expect(
      () => AttendanceCaptureBinding(
        operation: operation(),
        origin: b.origin,
        captureSession: id(7),
        captureRequest: id(9),
        issued: start,
        expires: captured,
      ),
      throwsFormatException,
    );
    expect(
      () => AttendanceCaptureBinding(
        operation: operation(),
        origin: b.origin,
        captureSession: id(7),
        captureRequest: id(9),
        issued: mid,
        expires: b.expires,
      ),
      throwsFormatException,
    );
    final applied = AttendanceReceipt.verify(b, reply(b));
    expect(applied.state, QueueStatus.acknowledged);
    expect(applied.timesheetId, id(10));
    final conflict = AttendanceReceipt.verify(
      b,
      reply(b, conflict: true, status: 200),
    );
    expect(conflict.state, QueueStatus.conflict);
    expect(conflict.version, 0);
    expect(conflict.timesheetId, isNull);
    for (final bad in [
      reply(b, status: 409),
      reply(b, status: 401),
      reply(b, status: 403),
      OrderHttpReply(201, 'text/plain', jsonEncode(receipt(b))),
      OrderHttpReply(
        201,
        'application/json',
        '${jsonEncode(receipt(b)).substring(0, jsonEncode(receipt(b)).length - 1)},"version":1}',
      ),
      for (final change in [
        {'digest': '0' * 64},
        {'digest': b.operation.digest.toLowerCase()},
        {'tenantId': id(99)},
        {'companyId': id(99)},
        {'membershipId': id(99)},
        {'userId': id(99)},
        {'deviceId': id(99)},
        {'operationId': id(99)},
        {'captureRevision': 3},
        {'captureRevision': '2'},
        {'version': 0},
        {'version': '1'},
        {'timesheetId': null},
        {'state': 'conflict'},
        {'extra': true},
      ])
        OrderHttpReply(
          201,
          'application/json',
          jsonEncode({...receipt(b), ...change}),
        ),
    ]) {
      expect(() => AttendanceReceipt.verify(b, bad), throwsFormatException);
    }
    final row = QueueItem(
      scope.profile,
      b.queueOriginal,
      QueueStatus.pending,
      null,
    );
    final plan = applied.planFor(row);
    expect(plan.expectedOriginal.payload, b.queueOriginal.payload);
    expect(plan.receipt.canonicalReceipt, applied.canonicalReceipt);
    expect(conflict.planFor(row).receipt.state, QueueStatus.conflict);
    expect(
      () => applied.planFor(
        QueueItem(
          scope.profile,
          OfflineOperation(
            b.operation.operationId,
            0,
            OperationKind.time,
            'legacy',
          ),
          QueueStatus.pending,
          null,
        ),
      ),
      throwsFormatException,
    );
    expect(
      () => applied.planFor(
        QueueItem(
          scope.profile,
          b.queueOriginal,
          QueueStatus.acknowledged,
          ServerSnapshot(1, b.queueOriginal.payload),
        ),
      ),
      throwsFormatException,
    );
    expect(row.status, QueueStatus.pending);
  });
  // Actual TLS transport/sign/receipt/race coverage now exercises the
  // protected DeviceQueue in attendance_delivery_attempt_test.dart. There
  // is deliberately no public injected-signer path in PersonalOnlineSession.
}
