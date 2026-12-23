import 'package:craftos_mobile/checklists/checklist_preview.dart';
import 'package:flutter_test/flutter_test.dart';

String id(int n) => '00000000-0000-0000-0000-${n.toString().padLeft(12, '0')}';

ChecklistDefinition definition({
  ChecklistKind kind = ChecklistKind.installation,
  int revision = 1,
  int templateRevision = 1,
  int branch = 3,
  int sheetVersion = 1,
  Iterable<ChecklistField>? fields,
  Iterable<ChecklistSheet>? sheets,
}) => ChecklistDefinition(
  version: (
    scope: (
      tenantId: id(1),
      companyId: id(2),
      branchId: id(branch),
      userId: id(4),
      membershipId: id(5),
      customerId: id(6),
      projectId: id(7),
      planRevision: 1,
      taskId: id(8),
      packageId: id(9),
      orderId: id(10),
      siteId: id(11),
    ),
    listId: id(12),
    revision: revision,
    templateId: id(13),
    templateRevision: templateRevision,
    kind: kind,
  ),
  fields:
      fields ??
      [
        (
          id: id(14),
          title: 'Montiert',
          kind: ChecklistFieldKind.step,
          required: true,
        ),
        (
          id: id(15),
          title: 'Undicht',
          kind: ChecklistFieldKind.yesNo,
          required: true,
        ),
        (
          id: id(16),
          title: 'Messwert',
          kind: ChecklistFieldKind.number,
          required: true,
        ),
        (
          id: id(17),
          title: 'Notiz',
          kind: ChecklistFieldKind.text,
          required: false,
        ),
      ],
  sheets:
      sheets ??
      [
        (
          documentId: id(18),
          versionId: id(19),
          version: sheetVersion,
          digest: 'a' * 64,
        ),
        (documentId: id(20), versionId: id(21), version: 1, digest: 'b' * 64),
      ],
);

ChecklistAccessSnapshot access(
  ChecklistDefinition d, {
  bool assigned = true,
  bool mayComplete = true,
  bool released = true,
  bool mayRead = true,
  Iterable<ChecklistSheetAccess>? sheets,
}) => ChecklistAccessSnapshot(
  definition: d,
  assigned: assigned,
  mayComplete: mayComplete,
  sheets:
      sheets ??
      d.sheets.reversed.map(
        (s) => (
          version: d.version,
          sheet: s,
          released: released,
          mayRead: mayRead,
        ),
      ),
);

ChecklistDraft validDraft(ChecklistDefinition d, ChecklistAccessSnapshot a) =>
    ChecklistDraft.start(d, a)
        .withAnswer(id(14), const ChecklistFlag(true))
        .withAnswer(id(15), const ChecklistFlag(false))
        .withAnswer(id(16), const ChecklistNumber('0'));

void main() {
  test(
    'all three checklist kinds: exact false and zero, no completion status',
    () {
      for (final kind in ChecklistKind.values) {
        final d = definition(kind: kind);
        final a = access(d);
        expect(
          previewChecklist(d, a, validDraft(d, a)),
          ChecklistPreviewStatus.provisional,
        );
        for (final missing in [14, 15, 16]) {
          expect(
            previewChecklist(
              d,
              a,
              validDraft(d, a).withAnswer(id(missing), null),
            ),
            ChecklistPreviewStatus.incomplete,
          );
        }
        expect(
          previewChecklist(
            d,
            a,
            validDraft(d, a).withAnswer(id(14), const ChecklistFlag(false)),
          ),
          ChecklistPreviewStatus.incomplete,
        );
        expect(
          previewChecklist(
            d,
            a,
            validDraft(d, a).withAnswer(id(17), const ChecklistText('   ')),
          ),
          ChecklistPreviewStatus.invalid,
        );
        expect(
          previewChecklist(
            d,
            a,
            validDraft(d, a).withAnswer(id(16), const ChecklistText('0')),
          ),
          ChecklistPreviewStatus.invalid,
        );
        expect(
          previewChecklist(
            d,
            a,
            validDraft(d, a).withAnswer(id(99), const ChecklistFlag(true)),
          ),
          ChecklistPreviewStatus.invalid,
        );
      }
    },
  );

  test(
    'exact decimal boundaries and invalid typed answers without rounding',
    () {
      for (final number in [
        '0',
        '-0',
        '0,5',
        '-2.75',
        '79228162514264337593543950335',
        '0.0000000000000000000000000001',
      ]) {
        expect(ChecklistNumber(number).valid, isTrue, reason: number);
      }
      for (final number in [
        '',
        ' ',
        '1,2.3',
        '1e3',
        'NaN',
        '1\n',
        '79228162514264337593543950336',
        '0.00000000000000000000000000001',
      ]) {
        expect(ChecklistNumber(number).valid, isFalse, reason: number);
      }
    },
  );

  test('missing/wrong/duplicate/revoked access denies the whole bundle', () {
    final d = definition();
    final a = access(d);
    final entry = a.sheets.first;
    final mismatched = (
      version: d.version,
      sheet: (
        documentId: entry.sheet.documentId,
        versionId: entry.sheet.versionId,
        version: 2,
        digest: entry.sheet.digest,
      ),
      released: true,
      mayRead: true,
    );
    for (final wrong in [
      null,
      access(d, assigned: false),
      access(d, mayComplete: false),
      access(d, mayRead: false),
      access(d, released: false),
      access(d, sheets: [entry]),
      access(d, sheets: [entry, entry]),
      access(d, sheets: [mismatched, a.sheets.last]),
      access(definition(branch: 99)),
      access(definition(revision: 2)),
      access(definition(templateRevision: 2)),
      access(definition(sheetVersion: 2)),
      access(definition()), // rebuilt same IDs are not independently authorized
    ]) {
      expect(
        previewChecklist(d, wrong, validDraft(d, a)),
        ChecklistPreviewStatus.blocked,
      );
    }
  });

  test('a previously ready draft never transfers to another authorization or revision', () {
    final old = definition();
    final oldAccess = access(old);
    final draft = validDraft(old, oldAccess);
    expect(
      previewChecklist(old, oldAccess, draft),
      ChecklistPreviewStatus.provisional,
    );
    expect(
      previewChecklist(old, access(old), draft),
      ChecklistPreviewStatus.blocked,
    );
    for (final fresh in [
      definition(branch: 99),
      definition(revision: 2),
      definition(templateRevision: 2),
      definition(sheetVersion: 2),
      definition(),
    ]) {
      final freshAccess = access(fresh);
      expect(
        previewChecklist(fresh, freshAccess, draft),
        ChecklistPreviewStatus.blocked,
      );
      expect(
        previewChecklist(fresh, freshAccess, null),
        ChecklistPreviewStatus.incomplete,
      );
    }
    expect(
      () => ChecklistDraft.start(old, access(old, released: false)),
      throwsArgumentError,
    );
    expect(() => draft.answers.clear(), throwsUnsupportedError);
    final changed = draft.withAnswer(id(14), const ChecklistFlag(false));
    expect(
      previewChecklist(old, oldAccess, changed),
      ChecklistPreviewStatus.incomplete,
    );
    expect(
      previewChecklist(old, oldAccess, draft),
      ChecklistPreviewStatus.provisional,
    );
  });

  test('immutable input, duplicate IDs and empty checklist rejected', () {
    final f = definition().fields.toList();
    final s = definition().sheets.toList();
    final d = definition(fields: f, sheets: s);
    f.clear();
    s.clear();
    expect(d.fields.length, 4);
    expect(d.sheets.length, 2);
    expect(() => d.fields.clear(), throwsUnsupportedError);
    expect(() => definition(fields: []), throwsArgumentError);
    expect(() => definition(sheets: []), throwsArgumentError);
    expect(
      () => definition(fields: [d.fields.first, d.fields.first]),
      throwsArgumentError,
    );
    expect(
      () => definition(sheets: [d.sheets.first, d.sheets.first]),
      throwsArgumentError,
    );
  });
}
