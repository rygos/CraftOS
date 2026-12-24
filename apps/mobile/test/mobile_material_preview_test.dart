import 'package:craftos_mobile/material/mobile_material_preview.dart';
import 'package:flutter_test/flutter_test.dart';

String id(int n) => '00000000-0000-4000-8000-${n.toString().padLeft(12, '0')}';
MaterialAssignment assignment({int branch = 3, int revision = 2}) => (
  tenantId: id(1), companyId: id(2), branchId: id(branch), userId: id(4),
  membershipId: id(5), employeeId: id(6), appointmentId: id(7),
  assignmentId: id(8), projectId: id(9), taskId: id(10), packageId: id(11),
  siteId: id(12), customerId: id(13), orderId: id(14), teamId: id(15),
  employeeRevision: 4, assignmentRevision: revision, allocationRevision: 3,
  projectRevision: 5,
);
const barcode = (kind: MaterialCodeKind.barcode, code: 'DICHTUNG-01');
const qr = (kind: MaterialCodeKind.qr, code: 'https://synthetic.invalid/part');
MaterialPin pin(MaterialAssignment a, {
  int warehouseBranch = 3,
  String accountFree = '9',
  String placeFree = '3',
  bool serial = false,
  bool batch = false,
  bool badLabel = false,
  int sequence = 8,
}) => (
  assignment: a, warehouseId: id(21), warehouseBranchId: id(warehouseBranch),
  placeId: id(22), accountId: id(23), productId: id(24), variantId: id(25),
  labelId: id(26), catalogRevision: 1, stockSequence: sequence,
  trackingRevision: serial || batch ? 2 : 0, policyRevision: 1,
  warehouseGrantRevision: 1, unit: 'STK', needsSerial: serial,
  needsBatch: batch, serial: serial && !badLabel ? 'SER-01' : null,
  batch: batch && !badLabel ? 'CHARGE-01' : null,
  accountAvailable: accountFree, labelFree: placeFree,
);
MaterialFixture fixture(MaterialAssignment a, {
  int request = 90,
  MaterialScan scan = barcode,
  MaterialPin? selected,
  bool synthetic = true,
  bool assigned = true,
  bool mayRead = true,
  bool matchRead = true,
  bool active = true,
  bool consume = true,
  bool shortage = true,
  bool ambiguous = false,
  bool missing = false,
}) {
  final match = (
    scan: scan, pin: selected ?? pin(a), active: active,
    mayRead: matchRead, mayConsume: consume, mayReportShortage: shortage,
  );
  return MaterialFixture(synthetic: synthetic, assignment: a,
      requestId: id(request), assigned: assigned, mayRead: mayRead,
      scan: scan, matches: missing ? [] : [
        match,
        if (ambiguous) (
          scan: scan, pin: selected ?? pin(a), active: false, mayRead: false,
          mayConsume: false, mayReportShortage: false,
        ),
      ]);
}
void fill(MaterialPreviewSession s, String quantity, MaterialAction action, {
  MaterialScan scan = barcode, String unit = 'STK',
}) {
  s.chooseCode(scan.kind);
  s.edit('code', scan.code);
  s.chooseAction(action);
  s.edit('quantity', quantity);
  s.edit('unit', unit);
  s.edit('reason', 'Dichtung ersetzt');
}

void main() {
  test('fixed point matches inventory bounds without rounding or conversion', () {
    final cases = {
      '0': '0', '0.000001': '0.000001', '0001.230000': '1.23',
      '999999999.999999': '999999999.999999', '0000000000000001': '1',
    };
    for (final entry in cases.entries) {
      expect(materialAmount(materialMicros(entry.key)!), entry.value);
    }
    for (final invalid in ['', '1,2', '.1', '1.', '1e2', '+1', '-1', '1.0000001',
      '1000000000', '1.2.3', ' 1', '1\n', '１', '00000000000000001']) {
      expect(materialMicros(invalid), isNull, reason: 'invalid exact quantity');
    }
    expect(materialMicros('0', positive: true), isNull);
    expect(materialMicros('0.000001'), BigInt.one);
  });

  test('only exact current synthetic assignment and one match before filtering', () {
    final a = assignment();
    for (final wrong in [
      fixture(a, synthetic: false), fixture(a, assigned: false),
      fixture(a, mayRead: false), fixture(a, matchRead: false),
      fixture(a, active: false), fixture(a, ambiguous: true), fixture(a, missing: true),
      fixture(a, selected: pin(assignment(branch: 99))),
      fixture(a, selected: pin(a, warehouseBranch: 99)),
      fixture(a, selected: pin(assignment(revision: 1))),
      fixture(a, selected: pin(a, accountFree: 'NaN')),
      fixture(a, selected: pin(a, sequence: -1)),
      fixture(a, selected: pin(a, serial: true, badLabel: true)),
      fixture(a, selected: pin(a, batch: true, badLabel: true)),
    ]) {
      final s = MaterialPreviewSession(a, wrong);
      fill(s, '1', MaterialAction.consume);
      expect(s.evaluate(wrong).state, anyOf(MaterialPreviewState.blocked, MaterialPreviewState.unavailable));
      expect(s.evaluate(wrong).match, isNull);
      expect(s.confirm(wrong), isNull);
    }
    final f = fixture(a);
    final s = MaterialPreviewSession(a, f);
    fill(s, '1', MaterialAction.consume);
    expect(s.evaluate(f).state, MaterialPreviewState.ready);
    expect(s.evaluate(fixture(a)).state, MaterialPreviewState.blocked);
    expect(s.evaluate(fixture(assignment(revision: 3))).state, MaterialPreviewState.blocked);
    expect(s.evaluate(null).state, MaterialPreviewState.blocked);
    expect(s.confirm(null), isNull);
    final other = MaterialPreviewSession(assignment(branch: 33), f);
    expect(other.evaluate(f).state, MaterialPreviewState.blocked);
    final badCode = MaterialPreviewSession(a, f);
    fill(badCode, '1', MaterialAction.consume,
        scan: (kind: MaterialCodeKind.barcode, code: 'dichtung-01'));
    expect(badCode.evaluate(f).state, MaterialPreviewState.unavailable);
    badCode.edit('code', 'DICHTUNG-01 ');
    expect(badCode.evaluate(f).state, MaterialPreviewState.invalid);
    badCode.edit('code', 'A' * 97);
    expect(badCode.previewMatch(f), isNull);
    expect(badCode.evaluate(f).state, MaterialPreviewState.invalid);
  });

  test('5 needed 3 free yields shortage only, distinct permission and immutable pending', () {
    final a = assignment(), f = fixture(assignment());
    final s = MaterialPreviewSession(a, f);
    fill(s, '5', MaterialAction.consume);
    final shortage = s.evaluate(f);
    expect(shortage.state, MaterialPreviewState.shortage);
    expect(materialAmount(shortage.missing!), '2');
    expect(s.confirm(f), isNull);
    s.chooseAction(MaterialAction.reportShortage);
    expect(s.evaluate(f).state, MaterialPreviewState.ready);
    final candidate = s.confirm(f)!;
    expect(candidate.action, MaterialAction.reportShortage);
    expect(candidate.requestId, f.requestId);
    expect(candidate.pin, f.matches.single.pin);
    expect(candidate.scan, barcode);
    expect(materialAmount(candidate.quantity), '5');
    expect(materialAmount(candidate.missing), '2');
    expect(s.evaluate(f).state, MaterialPreviewState.pending);
    s.edit('quantity', '9');
    s.chooseAction(MaterialAction.consume);
    expect(s.confirm(f), same(candidate));
    expect(s.confirm(fixture(a, request: 91)), isNull);
    expect(s.evaluate(fixture(a, selected: pin(a, placeFree: '2'))).state,
        MaterialPreviewState.blocked);
    s.discard();
    expect(s.candidate, isNull);
    expect(s.confirm(f), isNull);
    final consumeOnly = fixture(a, shortage: false);
    final denied = MaterialPreviewSession(a, consumeOnly);
    fill(denied, '5', MaterialAction.reportShortage);
    expect(denied.evaluate(consumeOnly).state, MaterialPreviewState.unavailable);
    expect(denied.evaluate(consumeOnly).missing, isNull);
    final shortageOnly = fixture(a, consume: false);
    final deniedConsume = MaterialPreviewSession(a, shortageOnly);
    fill(deniedConsume, '1', MaterialAction.consume);
    expect(deniedConsume.evaluate(shortageOnly).state, MaterialPreviewState.unavailable);
    final none = MaterialPreviewSession(a, f);
    fill(none, '3', MaterialAction.reportShortage);
    expect(none.evaluate(f).state, MaterialPreviewState.conflict);
    expect(none.confirm(f), isNull);
  });

  test('exact QR text, fixed unit and serial/batch rules, min of both free amounts', () {
    final a = assignment();
    final f = fixture(a, scan: qr, selected: pin(a, accountFree: '1.000001', placeFree: '9', batch: true));
    final s = MaterialPreviewSession(a, f);
    fill(s, '0.000001', MaterialAction.consume, scan: qr);
    expect(s.evaluate(f).state, MaterialPreviewState.ready);
    expect(s.confirm(f)!.pin.batch, 'CHARGE-01');
    expect(materialAmount(materialFree(f.matches.single.pin)!), '1.000001');
    final serial = fixture(a, selected: pin(a, serial: true));
    final wrong = MaterialPreviewSession(a, serial);
    fill(wrong, '2', MaterialAction.consume);
    expect(wrong.evaluate(serial).state, MaterialPreviewState.invalid);
    wrong.edit('quantity', '1');
    wrong.edit('unit', 'stk');
    expect(wrong.evaluate(serial).state, MaterialPreviewState.invalid);
    wrong.edit('unit', 'STK');
    wrong.edit('reason', 'not\nvalid');
    expect(wrong.evaluate(serial).state, MaterialPreviewState.invalid);
    wrong.edit('reason', 'Test');
    expect(wrong.confirm(serial)!.pin.serial, 'SER-01');
    final invalid = MaterialPreviewSession(a, f);
    fill(invalid, '1', MaterialAction.consume, scan: qr);
    invalid.chooseCode(MaterialCodeKind.barcode);
    expect(invalid.quantity, isEmpty);
    expect(invalid.action, isNull);
    expect(invalid.scan.code, isEmpty);
    expect(invalid.evaluate(f).state, MaterialPreviewState.incomplete);
  });
}
