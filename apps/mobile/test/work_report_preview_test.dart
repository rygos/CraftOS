import 'package:craftos_mobile/reports/work_report_preview.dart';
import 'package:flutter_test/flutter_test.dart';

String id(int n) => '00000000-0000-0000-0000-${n.toString().padLeft(12, '0')}';
ReportScope scope({int branch = 3, int planRevision = 1}) => (
  tenantId: id(1),
  companyId: id(2),
  branchId: id(branch),
  userId: id(4),
  membershipId: id(5),
  customerId: id(6),
  projectId: id(7),
  planRevision: planRevision,
  taskId: id(8),
  packageId: id(9),
  orderId: id(10),
  siteId: id(11),
);
ReportAssignment assignment({int branch = 3, int revision = 1}) => (
  scope: scope(branch: branch),
  employeeId: id(12),
  employeeRevision: 1,
  appointmentId: id(13),
  assignmentId: id(14),
  assignmentRevision: revision,
  allocationRevision: 1,
  teamId: null,
);
ReportMediaPin photo({int revision = 1}) => (
  documentId: id(16),
  versionId: id(17 + revision),
  version: revision,
  digest: (revision == 1 ? 'a' : 'b') * 64,
);
ReportChecklistPin checklist(ReportScope s, {int revision = 1}) => (
  scope: s,
  listId: id(22),
  revision: revision,
  templateId: id(23),
  templateRevision: 1,
  kind: ReportChecklistKind.maintenance,
  digest: (revision == 1 ? 'c' : 'd') * 64,
);
ReportDefinition definition({
  int branch = 3,
  int revision = 1,
  int reportRevision = 0,
  int photoRevision = 1,
  int checklistRevision = 1,
  bool noEvidence = false,
}) {
  final a = assignment(branch: branch, revision: revision);
  return ReportDefinition(
    assignment: a,
    head: (
      id: id(24),
      expectedRevision: reportRevision,
      previousDigest: reportRevision == 0 ? null : 'e' * 64,
    ),
    media: noEvidence ? [] : [photo(revision: photoRevision)],
    checklists: noEvidence
        ? []
        : [checklist(a.scope, revision: checklistRevision)],
  );
}

ReportAccessSnapshot access(
  ReportDefinition d, {
  bool assigned = true,
  bool mayPrepare = true,
  bool ready = true,
  bool mayRead = true,
  bool completed = true,
  Iterable<ReportMediaRelease>? media,
  Iterable<ReportChecklistRelease>? checklists,
  Iterable<ReportMediaPin>? requiredMedia,
  Iterable<ReportChecklistPin>? requiredChecklists,
}) => ReportAccessSnapshot(
  definition: d,
  assigned: assigned,
  mayPrepare: mayPrepare,
  media:
      media ??
      d.media.map(
        (p) =>
            (assignment: d.assignment, pin: p, ready: ready, mayRead: mayRead),
      ),
  checklists:
      checklists ??
      d.checklists.map(
        (p) => (
          assignment: d.assignment,
          pin: p,
          completionVerified: completed,
          mayRead: mayRead,
        ),
      ),
  requiredMedia: requiredMedia ?? d.media,
  requiredChecklists: requiredChecklists ?? d.checklists,
);
ReportDraft readyDraft(ReportDefinition d, ReportAccessSnapshot a) =>
    ReportDraft.start(d, a)
        .edit(ReportInput.work, 'Heizung geprüft')
        .edit(ReportInput.result, 'Anlage läuft')
        .choose(OpenFindings.findings)
        .edit(ReportInput.findings, 'Druck prüfen\nDichtung tauschen');

void main() {
  test(
    'one validation result distinguishes missing, invalid and rejected edits',
    () {
      final d = definition();
      final a = access(d);
      final empty = reportFeedback(d, a, null)!;
      expect(empty.validInputs, 0);
      expect(empty.problems.keys, containsAll(ReportInput.values));
      expect(
        empty.problems.values.every((p) => p.issue == ReportIssue.missing),
        isTrue,
      );
      expect(() => empty.problems.clear(), throwsUnsupportedError);
      final ready = readyDraft(d, a);
      final changed = ready
          .edit(ReportInput.work, 'x' * (reportTextLimit + 1))
          .edit(ReportInput.result, '')
          .edit(ReportInput.findings, 'Prüfen\n\nTauschen');
      final check = reportFeedback(d, a, changed)!;
      expect(check.status, ReportPreviewStatus.invalid);
      expect(check.validInputs, 0);
      expect(check.problems, {
        ReportInput.work: (issue: ReportIssue.rejected, line: null),
        ReportInput.result: (issue: ReportIssue.missing, line: null),
        ReportInput.findings: (issue: ReportIssue.blank, line: 2),
      });
      expect(changed.work, ready.work);
      final fixed = changed
          .edit(ReportInput.work, 'Geprüft')
          .choose(OpenFindings.none);
      expect(reportFeedback(d, a, fixed)!.validInputs, 2);
      expect(previewReport(d, a, fixed), ReportPreviewStatus.incomplete);
      expect(reportFeedback(d, a, ready)!.validInputs, 3);
      expect(ready.findings, 'Druck prüfen\nDichtung tauschen');
      expect(check.problems, hasLength(3));
    },
  );

  test('first offending line and exact UTF-8 boundaries are actionable', () {
    final d = definition();
    final a = access(d);
    final draft = readyDraft(d, a);
    ReportProblem? finding(String text) => reportFeedback(
      d,
      a,
      draft.edit(ReportInput.findings, text),
    )!.problems[ReportInput.findings];
    expect(finding(List.filled(32, 'ä' * 256).join('\n')), isNull);
    expect(finding(List.filled(33, 'Punkt').join('\n')), (
      issue: ReportIssue.tooMany,
      line: null,
    ));
    expect(finding('A\nB\n'), (issue: ReportIssue.blank, line: 3));
    expect(finding('A\n${'ä' * 257}\n'), (issue: ReportIssue.tooLong, line: 2));
    expect(finding('A\nB\u0000'), (
      issue: ReportIssue.invalidCharacter,
      line: 2,
    ));
    expect(finding(String.fromCharCode(0xd800)), (
      issue: ReportIssue.invalidCharacter,
      line: 1,
    ));
    expect(finding(''), (issue: ReportIssue.missing, line: null));
  });

  test(
    'work, result and explicit findings; none and multiple findings differ',
    () {
      final d = definition();
      final a = access(d);
      final ready = readyDraft(d, a);
      expect(previewReport(d, a, ready), ReportPreviewStatus.provisional);
      expect(
        previewReport(d, a, ready.edit(ReportInput.work, '')),
        ReportPreviewStatus.incomplete,
      );
      expect(
        previewReport(d, a, ready.edit(ReportInput.result, '')),
        ReportPreviewStatus.incomplete,
      );
      expect(
        previewReport(d, a, ready.choose(OpenFindings.unspecified)),
        ReportPreviewStatus.incomplete,
      );
      expect(
        previewReport(d, a, ready.edit(ReportInput.findings, '')),
        ReportPreviewStatus.incomplete,
      );
      expect(
        previewReport(
          d,
          a,
          ready.edit(ReportInput.findings, 'Befund\n\nweiter'),
        ),
        ReportPreviewStatus.invalid,
      );
      expect(
        previewReport(d, a, ready.edit(ReportInput.work, '  ')),
        ReportPreviewStatus.invalid,
      );
      final none = ready.choose(OpenFindings.none);
      expect(none.findings, isEmpty);
      expect(previewReport(d, a, none), ReportPreviewStatus.provisional);
      expect(
        previewReport(d, a, none.choose(OpenFindings.findings)),
        ReportPreviewStatus.incomplete,
      );
      expect(ready.findings, 'Druck prüfen\nDichtung tauschen');
    },
  );
  test('strict UTF8 byte length, control and surrogate rejection; no silent truncation', () {
    expect(validReportText('ä' * 2048, 4096), isTrue);
    expect(validReportText('ä' * 2049, 4096), isFalse);
    expect(validReportText('🌡' * 1024, 4096), isTrue);
    expect(validReportText('🌡' * 1025, 4096), isFalse);
    for (final text in [
      '\u0000',
      'a\r',
      'a\u007f',
      'a\u0085',
      String.fromCharCode(0xd800),
      String.fromCharCode(0xdc00),
    ]) {
      expect(validReportText(text, 4096), isFalse);
    }
    expect(validReportText('a\nb\tc', 4096), isTrue);
    final d = definition();
    final a = access(d);
    final ready = readyDraft(d, a);
    final rejected = ready.edit(ReportInput.work, 'x' * 4097);
    expect(rejected.work, ready.work);
    expect(previewReport(d, a, rejected), ReportPreviewStatus.invalid);
    expect(
      previewReport(d, a, rejected.edit(ReportInput.work, 'neu')),
      ReportPreviewStatus.provisional,
    );
    expect(
      previewReport(
        d,
        a,
        ready.edit(ReportInput.findings, List.filled(33, 'Punkt').join('\n')),
      ),
      ReportPreviewStatus.invalid,
    );
    expect(
      previewReport(d, a, ready.edit(ReportInput.findings, 'ä' * 257)),
      ReportPreviewStatus.invalid,
    );
  });
  test('same IDs but changing report/branch/release/photo/checklist revisions cannot reuse old draft', () {
    final old = definition();
    final a = access(old);
    final draft = readyDraft(old, a);
    expect(previewReport(old, a, draft), ReportPreviewStatus.provisional);
    expect(previewReport(old, access(old), draft), ReportPreviewStatus.blocked);
    expect(reportFeedback(old, access(old), draft), isNull);
    for (final fresh in [
      definition(),
      definition(branch: 99),
      definition(revision: 2),
      definition(reportRevision: 1),
      definition(photoRevision: 2),
      definition(checklistRevision: 2),
    ]) {
      final b = access(fresh);
      expect(previewReport(fresh, b, draft), ReportPreviewStatus.blocked);
      expect(reportFeedback(fresh, b, draft), isNull);
      expect(previewReport(fresh, b, null), ReportPreviewStatus.incomplete);
    }
    expect(old.media.single, photo());
    expect(old.checklists.single.revision, 1);
    expect(() => old.media.clear(), throwsUnsupportedError);
    expect(() => draft.rejected.clear(), throwsUnsupportedError);
  });
  test('exact current selected and required evidence; no unknown/duplicate/revoked release', () {
    final d = definition();
    final a = access(d);
    final draft = readyDraft(d, a);
    for (final denied in [
      null,
      access(d, assigned: false),
      access(d, mayPrepare: false),
      access(d, ready: false),
      access(d, mayRead: false),
      access(d, completed: false),
      access(d, media: []),
      access(d, checklists: []),
      access(d, media: [a.media.single, a.media.single]),
      access(d, checklists: [a.checklists.single, a.checklists.single]),
      access(d, requiredMedia: [photo(revision: 2)]),
      access(
        d,
        media: [
          (
            assignment: assignment(branch: 99),
            pin: photo(),
            ready: true,
            mayRead: true,
          ),
        ],
      ),
      access(
        d,
        checklists: [
          (
            assignment: d.assignment,
            pin: checklist(scope(branch: 99)),
            completionVerified: true,
            mayRead: true,
          ),
        ],
      ),
    ]) {
      expect(previewReport(d, denied, draft), ReportPreviewStatus.blocked);
      expect(reportFeedback(d, denied, draft), isNull);
      if (denied != null) {
        expect(() => ReportDraft.start(d, denied), throwsArgumentError);
      }
    }
    final incomplete = definition(noEvidence: true);
    final b = access(
      incomplete,
      media: [
        (
          assignment: incomplete.assignment,
          pin: photo(),
          ready: true,
          mayRead: true,
        ),
      ],
      requiredMedia: [photo()],
    );
    expect(b.allows(incomplete), isTrue);
    expect(
      previewReport(incomplete, b, readyDraft(incomplete, b)),
      ReportPreviewStatus.incomplete,
    );
    final noRequired = access(incomplete);
    expect(
      previewReport(incomplete, noRequired, readyDraft(incomplete, noRequired)),
      ReportPreviewStatus.provisional,
    );
  });
}
