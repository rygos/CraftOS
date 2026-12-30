import 'dart:convert';
import 'dart:typed_data';

import 'package:crypto/crypto.dart';

import '../checklists/checklist_preview.dart';
import 'order_package.dart';

/// Descriptive data only. Scope comes from the supplied manifest, including
/// the identities that are not repeated in the order metadata.
typedef OfflineOrderMetadata = ({
  OfflineDownloadScope scope,
  String orderNumber,
  ChecklistDefinition checklist,
});

Never _invalid() => throw const FormatException('Unsupported offline metadata');

Uint8List _checkedBytes(Uint8List input, OfflineContentReference expected) {
  if (input.isEmpty ||
      input.length > 256 * 1024 ||
      input.length != expected.size) {
    _invalid();
  }
  final bytes = Uint8List.fromList(input);
  if (sha256.convert(bytes).toString() != expected.digest) _invalid();
  return bytes;
}

List<Object?> _array(Object? value, int length) {
  if (value is! List<Object?> || value.length != length) _invalid();
  return value;
}

List<Object?> _decode(Uint8List bytes, int length) {
  // The V1 producer emits a single array without a BOM or trailing bytes.
  if (bytes.first != 0x5b || bytes.last != 0x5d) _invalid();
  try {
    return _array(jsonDecode(utf8.decode(bytes)), length);
  } on FormatException {
    // Decoder exceptions can include the original input.
    _invalid();
  }
}

String _text(Object? value, int limit) {
  if (value is! String || value.length > limit || value.trim().isEmpty) {
    _invalid();
  }
  for (final rune in value.runes) {
    if (rune < 32 ||
        (rune >= 127 && rune <= 159) ||
        (rune >= 0xd800 && rune <= 0xdfff)) {
      _invalid();
    }
  }
  return value;
}

// JSON doubles can compare equal to an int. Reject them before comparison.
int _positiveInt(Object? value) {
  if (value is! int || value < 1 || value > 9007199254740991) _invalid();
  return value;
}

ChecklistField _field(Object? value) {
  final row = _array(value, 4);
  final id = row[0];
  final requiredField = row[3];
  if (id is! String || requiredField is! bool) _invalid();
  return (
    id: id,
    title: _text(row[1], 200),
    kind: switch (_positiveInt(row[2])) {
      1 => ChecklistFieldKind.step,
      2 => ChecklistFieldKind.yesNo,
      3 => ChecklistFieldKind.number,
      4 => ChecklistFieldKind.text,
      _ => _invalid(),
    },
    required: requiredField,
  );
}

ChecklistSheet _sheet(Object? value, OfflineRequiredDocument document) {
  final row = _array(value, 4);
  if (row[0] != document.document ||
      row[1] != document.versionId ||
      _positiveInt(row[2]) != document.version ||
      row[3] != document.content.digest) {
    _invalid();
  }
  return (
    documentId: document.document,
    versionId: document.versionId,
    version: document.version,
    digest: document.content.digest,
  );
}

/// Checks local interpretability separately from byte completeness. Throws a
/// fixed FormatException on mismatch. This isolated decoder checks no document
/// bodies, storage commit, session or release. A future readiness gate must
/// independently verify all of those before offering an offline order.
OfflineOrderMetadata decodeOfflineOrderMetadata({
  required OfflineOrderManifest manifest,
  required Uint8List orderBytes,
  required Uint8List checklistBytes,
}) {
  final order = _checkedBytes(orderBytes, manifest.orderContent);
  final checklist = _checkedBytes(checklistBytes, manifest.checklistContent);
  final o = _decode(order, 10);
  final s = manifest.scope;
  if (o[0] != 'CraftOS offline order metadata v1' ||
      o[2] != s.assignment ||
      _positiveInt(o[3]) != s.assignmentRevision ||
      _positiveInt(o[4]) != s.allocationRevision ||
      _positiveInt(o[5]) != s.projectRevision ||
      o[6] != s.task ||
      o[7] != s.package ||
      o[8] != s.order ||
      o[9] != s.site) {
    _invalid();
  }
  final number = _text(o[1], 120);
  final c = _decode(checklist, 8);
  final v = manifest.checklist;
  if (c[0] != 'CraftOS offline checklist metadata v1' ||
      c[1] != v.list ||
      _positiveInt(c[2]) != v.revision ||
      c[3] != v.template ||
      _positiveInt(c[4]) != v.templateRevision) {
    _invalid();
  }
  final fields = c[6];
  if (fields is! List<Object?> || fields.isEmpty || fields.length > 100) {
    _invalid();
  }
  final docs = manifest.documents; // Already unique and sorted by document ID.
  final sheets = _array(c[7], docs.length);
  final ChecklistVersion version = (
    scope: (
      tenantId: s.tenant,
      companyId: s.company,
      branchId: s.branch,
      userId: s.user,
      membershipId: s.membership,
      customerId: s.customer,
      projectId: s.project,
      planRevision: s.projectRevision,
      taskId: s.task,
      packageId: s.package,
      orderId: s.order,
      siteId: s.site,
    ),
    listId: v.list,
    revision: v.revision,
    templateId: v.template,
    templateRevision: v.templateRevision,
    kind: switch (_positiveInt(c[5])) {
      1 => ChecklistKind.installation,
      2 => ChecklistKind.inspection,
      3 => ChecklistKind.maintenance,
      _ => _invalid(),
    },
  );
  // Reuse the preview's UUID, uniqueness and immutable collection checks.
  try {
    return (
      scope: s,
      orderNumber: number,
      checklist: ChecklistDefinition(
        version: version,
        fields: fields.map(_field),
        sheets: [
          for (var i = 0; i < docs.length; i++) _sheet(sheets[i], docs[i]),
        ],
      ),
    );
  } on ArgumentError {
    _invalid();
  }
}
