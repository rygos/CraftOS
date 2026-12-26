import 'dart:io';

import 'package:craftos_mobile/conflicts/conflict_preview.dart';

String _id(int i) => '00000000-0000-4000-8000-${i.toString().padLeft(12, '0')}';

ConflictTarget _target({
  CriticalKind kind = CriticalKind.material,
  int branch = 3,
  int device = 12,
  int assignment = 2,
  int target = 15,
  String? stamp,
}) => (
  kind: kind,
  targetId: _id(target),
  scope: (
    tenantId: _id(1),
    companyId: _id(2),
    branchId: _id(branch),
    userId: _id(4),
    membershipId: _id(5),
    customerId: _id(6),
    projectId: _id(7),
    planRevision: 4,
    taskId: _id(8),
    packageId: _id(9),
    orderId: _id(10),
    siteId: _id(11),
    employeeId: _id(18),
    deviceId: _id(device),
    appointmentId: _id(13),
    assignmentId: _id(14),
    assignmentRevision: assignment,
    allocationRevision: 9,
    workplaceStamp: stamp ?? 'A' * 64,
  ),
);

LocalChange _draft(
  ConflictTarget t, {
  int base = 7,
  String? digest,
  int operation = 16,
}) => (
  target: t,
  operationId: _id(operation),
  expectedRevision: base,
  payloadDigest: digest ?? 'a' * 64,
);

ServerSnapshot _snapshot(ConflictTarget t, int revision, String digest) =>
    (target: t, revision: revision, payloadDigest: digest);

ConflictReceipt _receipt(
  LocalChange draft,
  ServerSnapshot past, {
  int id = 17,
  ReceiptStatus state = ReceiptStatus.conflict,
}) => (receiptId: _id(id), status: state, original: draft, atConflict: past);

void main() {
  var count = 0;
  void check(bool ok, String name) {
    if (!ok) {
      throw StateError(name);
    }
    count++;
  }

  for (final kind in CriticalKind.values) {
    final t = _target(kind: kind);
    final local = _draft(t);
    final past = _snapshot(t, 8, 'b' * 64);
    final receipt = _receipt(local, past);
    final now = _snapshot(t, 9, 'c' * 64);
    final selected = (
      receipt: receipt,
      current: now,
      review: ReviewStatus.open,
    );
    ConflictPreview show({
      ConflictSelection? basis,
      LocalChange? draft,
      ConflictReceipt? history,
      ServerSnapshot? current,
    }) => previewConflict(
      selected: basis ?? selected,
      local: draft ?? local,
      receipt: history ?? receipt,
      server: current ?? now,
    );

    void unavailable(ConflictPreview p) => check(
      p.lines == null && p.status == 'Vergleich nicht verfügbar',
      'invalid comparison $kind',
    );

    final original = show();
    check(
      original.status == 'Manuelle Entscheidung erforderlich' &&
          original.lines?.category ==
              (kind == CriticalKind.money ? 'Geld' : 'Material') &&
          original.lines?.local ==
              'Lokale Änderung auf Basis von Revision 7.' &&
          original.lines?.server == 'Konflikt bei Serverrevision 8. Aktuelle Serverrevision 9. Serverinhalt seit dem Konflikt geändert.',
      'comparison $kind',
    );
    for (final current in [past, _snapshot(t, 9, past.payloadDigest)]) {
      final view = show(
        basis: (receipt: receipt, current: current, review: ReviewStatus.open),
        current: current,
      );
      check(
        view.status == original.status &&
            view.lines!.server.contains('Gleicher Serverinhalt'),
        'still open',
      );
    }
    for (var i = 0; i < 4; i++) {
      unavailable(
        previewConflict(
          selected: i == 0 ? null : selected,
          local: i == 1 ? null : local,
          receipt: i == 2 ? null : receipt,
          server: i == 3 ? null : now,
        ),
      );
    }
    for (final review in [ReviewStatus.decided, ReviewStatus.unknown]) {
      unavailable(
        show(basis: (receipt: receipt, current: now, review: review)),
      );
    }
    unavailable(show(draft: _draft(t, base: 6)));
    unavailable(show(draft: _draft(t, operation: 20)));
    unavailable(show(draft: _draft(t, digest: 'f' * 64)));
    unavailable(show(history: _receipt(local, past, id: 19)));
    unavailable(show(history: _receipt(local, _snapshot(t, 8, 'd' * 64))));
    unavailable(show(current: past));
    unavailable(show(current: _snapshot(t, 10, now.payloadDigest)));
    unavailable(show(current: _snapshot(t, 9, 'f' * 64)));

    // Self-consistent input pins must not mask impossible mixed histories.
    void invalid(ConflictReceipt history, ServerSnapshot current) {
      unavailable(
        show(
          basis: (
            receipt: history,
            current: current,
            review: ReviewStatus.open,
          ),
          draft: history.original,
          history: history,
          current: current,
        ),
      );
    }

    for (final other in [
      _target(kind: kind, branch: 20),
      _target(kind: kind, device: 21),
      _target(kind: kind, assignment: 3),
      _target(kind: kind, stamp: 'B' * 64),
      _target(kind: kind, target: 22),
      _target(kind: CriticalKind.values.firstWhere((k) => k != kind)),
    ]) {
      invalid(receipt, _snapshot(other, 9, now.payloadDigest));
      invalid(_receipt(local, _snapshot(other, 8, past.payloadDigest)), now);
    }
    for (final state in [ReceiptStatus.pending, ReceiptStatus.acknowledged]) {
      invalid(_receipt(local, past, state: state), now);
    }
    invalid(_receipt(local, past, id: 16), now);
    invalid(_receipt(_draft(t, base: -1), past), now);
    invalid(_receipt(_draft(t, base: 9), past), now);
    invalid(_receipt(_draft(t, digest: '0' * 64), past), now);
    invalid(receipt, _snapshot(t, 7, now.payloadDigest));
    invalid(receipt, _snapshot(t, 8, now.payloadDigest));
    invalid(receipt, _snapshot(t, 9, 'B' * 64));
    invalid(receipt, _snapshot(t, 9007199254740992, now.payloadDigest));
    for (final malformed in [
      _target(kind: kind, assignment: 0),
      _target(kind: kind, stamp: 'a' * 64),
    ]) {
      invalid(
        _receipt(
          _draft(malformed),
          _snapshot(malformed, 8, past.payloadDigest),
        ),
        _snapshot(malformed, 9, now.payloadDigest),
      );
    }
    check(
      show() == original &&
          local == _draft(t) &&
          receipt == _receipt(_draft(t), _snapshot(t, 8, 'b' * 64)) &&
          now == _snapshot(t, 9, 'c' * 64),
      'repeat and original history',
    );
  }
  stdout.writeln('$count synthetic conflict preview checks passed');
}
