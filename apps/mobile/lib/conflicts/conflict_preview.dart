// Synthetic display only. No queue, authority, decision or write capability.
// Mirrors the pins of FieldService's ConflictWorkScope and ManualConflictBasis.
typedef ConflictScope = ({
  String tenantId,
  String companyId,
  String branchId,
  String userId,
  String membershipId,
  String customerId,
  String projectId,
  int planRevision,
  String taskId,
  String packageId,
  String orderId,
  String siteId,
  String employeeId,
  String deviceId,
  String appointmentId,
  String assignmentId,
  int assignmentRevision,
  int allocationRevision,
  String workplaceStamp,
});

enum CriticalKind { material, money }

enum ReceiptStatus { pending, acknowledged, conflict }

enum ReviewStatus { unknown, open, decided }

typedef ConflictTarget = ({
  ConflictScope scope,
  CriticalKind kind,
  String targetId,
});
typedef LocalChange = ({
  ConflictTarget target,
  String operationId,
  int expectedRevision,
  String payloadDigest,
});
typedef ServerSnapshot = ({
  ConflictTarget target,
  int revision,
  String payloadDigest,
});
typedef ConflictReceipt = ({
  String receiptId,
  ReceiptStatus status,
  LocalChange original,
  ServerSnapshot atConflict,
});

/// Independently selected synthetic comparison. A terminal conflict receipt
/// alone cannot say whether a manual decision has already been recorded.
typedef ConflictSelection = ({
  ConflictReceipt receipt,
  ServerSnapshot current,
  ReviewStatus review,
});

typedef ConflictLines = ({String category, String local, String server});
typedef ConflictPreview = ({String status, ConflictLines? lines});
const ConflictPreview _unavailable = (
  status: 'Vergleich nicht verfügbar',
  lines: null,
);

final _uuid = RegExp(
  r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
);
final _stamp = RegExp(r'^[0-9A-F]{64}$');
final _digest = RegExp(r'^[0-9a-f]{64}$');
bool _id(String value) =>
    value.length == 36 &&
    value != '00000000-0000-0000-0000-000000000000' &&
    _uuid.hasMatch(value);
bool _pin(String value, RegExp format) =>
    value.length == 64 && value != '0' * 64 && format.hasMatch(value);
bool _revision(int value) => value >= 0 && value <= 9007199254740991;

bool _validScope(ConflictScope s) =>
    [
      s.tenantId,
      s.companyId,
      s.branchId,
      s.userId,
      s.membershipId,
      s.customerId,
      s.projectId,
      s.taskId,
      s.packageId,
      s.orderId,
      s.siteId,
      s.employeeId,
      s.deviceId,
      s.appointmentId,
      s.assignmentId,
    ].every(_id) &&
    [
      s.planRevision,
      s.assignmentRevision,
      s.allocationRevision,
    ].every((r) => r > 0 && _revision(r)) &&
    _pin(s.workplaceStamp, _stamp);

/// Compare the separately supplied local draft, receipt and current snapshot
/// to one exact selection. No raw identifiers, payloads or digests leave here.
ConflictPreview previewConflict({
  required ConflictSelection? selected,
  required LocalChange? local,
  required ConflictReceipt? receipt,
  required ServerSnapshot? server,
}) {
  if (selected == null ||
      selected.review != ReviewStatus.open ||
      local == null ||
      receipt == null ||
      server == null ||
      receipt != selected.receipt ||
      server != selected.current ||
      receipt.status != ReceiptStatus.conflict ||
      local != receipt.original) {
    return _unavailable;
  }
  final past = receipt.atConflict;
  final target = local.target;
  if (past.target != target ||
      server.target != target ||
      !_validScope(target.scope) ||
      !_id(target.targetId) ||
      !_id(local.operationId) ||
      !_id(receipt.receiptId) ||
      local.operationId == receipt.receiptId ||
      ![
        local.expectedRevision,
        past.revision,
        server.revision,
      ].every(_revision) ||
      ![
        local.payloadDigest,
        past.payloadDigest,
        server.payloadDigest,
      ].every((d) => _pin(d, _digest)) ||
      local.expectedRevision > past.revision ||
      server.revision < past.revision ||
      (server.revision == past.revision && server != past)) {
    return _unavailable;
  }

  // A local operation is an intent, not a server snapshot. Only the two
  // server states have comparable content pins. Never infer quantity or price.
  final change = server.payloadDigest == past.payloadDigest
      ? 'Gleicher Serverinhalt wie beim Konflikt.'
      : 'Serverinhalt seit dem Konflikt geändert.';
  return (
    status: 'Manuelle Entscheidung erforderlich',
    lines: (
      category: target.kind == CriticalKind.material ? 'Material' : 'Geld',
      local:
          'Lokale Änderung auf Basis von Revision ${local.expectedRevision}.',
      server:
          'Konflikt bei Serverrevision ${past.revision}. '
          'Aktuelle Serverrevision ${server.revision}. $change',
    ),
  );
}
