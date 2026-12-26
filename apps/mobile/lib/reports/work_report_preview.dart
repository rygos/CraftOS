import 'dart:convert';

// Isolated client read/edit contract aligned with FieldService WorkReport.
// A trusted future adapter supplies the verified current assignment, report
// head and evidence. These objects confer no rights and produce no server
// version, digest, signature, persistence or completion.
typedef ReportScope = ({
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
});
typedef ReportAssignment = ({
  ReportScope scope,
  String employeeId,
  int employeeRevision,
  String appointmentId,
  String assignmentId,
  int assignmentRevision,
  int allocationRevision,
  String? teamId,
});
typedef ReportHead = ({
  String id,
  int expectedRevision,
  String? previousDigest,
});
typedef ReportMediaPin = ({
  String documentId,
  String versionId,
  int version,
  String digest,
});

enum ReportChecklistKind { installation, inspection, maintenance }

typedef ReportChecklistPin = ({
  ReportScope scope,
  String listId,
  int revision,
  String templateId,
  int templateRevision,
  ReportChecklistKind kind,
  String digest,
});
typedef ReportMediaRelease = ({
  ReportAssignment assignment,
  ReportMediaPin pin,
  bool ready,
  bool mayRead,
});
typedef ReportChecklistRelease = ({
  ReportAssignment assignment,
  ReportChecklistPin pin,
  bool completionVerified,
  bool mayRead,
});

enum ReportPreviewStatus { blocked, invalid, incomplete, provisional }

enum ReportInput { work, result, findings }

enum OpenFindings { unspecified, none, findings }

const reportTextLimit = 4096;
const reportFindingLimit = 512;
const reportFindingCount = 32;
const reportFindingsInputLimit =
    reportFindingCount * (reportFindingLimit + 1) - 1;
const _evidenceLimit = 16;
final _idPattern = RegExp(
  r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
);
final _digestPattern = RegExp(r'^[0-9a-f]{64}$');
bool _id(String id) =>
    id.length == 36 &&
    _idPattern.hasMatch(id) &&
    id != '00000000-0000-0000-0000-000000000000';
bool _digest(String? value) =>
    value != null && value.length == 64 && _digestPattern.hasMatch(value);
bool _scope(ReportScope s) =>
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
    ].every(_id) &&
    s.planRevision > 0;
bool _assignment(ReportAssignment a) =>
    _scope(a.scope) &&
    [a.employeeId, a.appointmentId, a.assignmentId].every(_id) &&
    (a.teamId == null || _id(a.teamId!)) &&
    a.employeeRevision > 0 &&
    a.assignmentRevision > 0 &&
    a.allocationRevision > 0;
bool _head(ReportHead h) =>
    _id(h.id) &&
    h.expectedRevision >= 0 &&
    h.expectedRevision < 9223372036854775807 &&
    (h.expectedRevision == 0
        ? h.previousDigest == null
        : _digest(h.previousDigest));
bool _media(Iterable<ReportMediaPin> pins) =>
    pins.length <= _evidenceLimit &&
    pins.every(
      (p) =>
          _id(p.documentId) &&
          _id(p.versionId) &&
          p.version > 0 &&
          _digest(p.digest),
    ) &&
    pins.map((p) => p.documentId).toSet().length == pins.length &&
    pins.map((p) => p.versionId).toSet().length == pins.length;
bool _checklists(Iterable<ReportChecklistPin> pins, ReportScope s) =>
    pins.length <= _evidenceLimit &&
    pins.every(
      (p) =>
          p.scope == s &&
          _id(p.listId) &&
          _id(p.templateId) &&
          p.revision > 0 &&
          p.templateRevision > 0 &&
          _digest(p.digest),
    ) &&
    pins.map((p) => p.listId).toSet().length == pins.length;

final class ReportDefinition {
  ReportDefinition({
    required this.assignment,
    required this.head,
    required Iterable<ReportMediaPin> media,
    required Iterable<ReportChecklistPin> checklists,
  }) : media = List.unmodifiable(media),
       checklists = List.unmodifiable(checklists) {
    if (!_assignment(assignment) ||
        !_head(head) ||
        !_media(this.media) ||
        !_checklists(this.checklists, assignment.scope)) {
      throw ArgumentError('Invalid report definition');
    }
  }
  final ReportAssignment assignment;
  final ReportHead head;
  final List<ReportMediaPin> media;
  final List<ReportChecklistPin> checklists;
}

/// The integrator must independently verify personal session/assignment,
/// report head, exact document version/content and completed checklist digest
/// against today's authorized server state. No file bytes or local grants here.
final class ReportAccessSnapshot {
  ReportAccessSnapshot({
    required this.definition,
    required this.assigned,
    required this.mayPrepare,
    required Iterable<ReportMediaRelease> media,
    required Iterable<ReportChecklistRelease> checklists,
    required Iterable<ReportMediaPin> requiredMedia,
    required Iterable<ReportChecklistPin> requiredChecklists,
  }) : media = List.unmodifiable(media),
       checklists = List.unmodifiable(checklists),
       requiredMedia = List.unmodifiable(requiredMedia),
       requiredChecklists = List.unmodifiable(requiredChecklists);
  final ReportDefinition definition;
  final bool assigned;
  final bool mayPrepare;
  final List<ReportMediaRelease> media;
  final List<ReportChecklistRelease> checklists;
  final List<ReportMediaPin> requiredMedia;
  final List<ReportChecklistPin> requiredChecklists;

  bool allows(ReportDefinition d) {
    if (!identical(definition, d) ||
        !assigned ||
        !mayPrepare ||
        !_media(requiredMedia) ||
        !_checklists(requiredChecklists, d.assignment.scope) ||
        media.length > _evidenceLimit ||
        checklists.length > _evidenceLimit ||
        media.any(
          (r) => r.assignment != d.assignment || !r.ready || !r.mayRead,
        ) ||
        checklists.any(
          (r) =>
              r.assignment != d.assignment ||
              !r.completionVerified ||
              !r.mayRead,
        )) {
      return false;
    }
    final releasedMedia = media.map((r) => r.pin).toList();
    final releasedChecklists = checklists.map((r) => r.pin).toList();
    return _media(releasedMedia) &&
        _checklists(releasedChecklists, d.assignment.scope) &&
        [...d.media, ...requiredMedia].every(releasedMedia.contains) &&
        [
          ...d.checklists,
          ...requiredChecklists,
        ].every(releasedChecklists.contains);
  }

  bool allRequiredSelected(ReportDefinition d) =>
      allows(d) &&
      requiredMedia.every(d.media.contains) &&
      requiredChecklists.every(d.checklists.contains);
}

int reportInputLimit(ReportInput field) =>
    field == ReportInput.findings ? reportFindingsInputLimit : reportTextLimit;

enum ReportIssue {
  missing,
  rejected,
  blank,
  invalidCharacter,
  tooLong,
  tooMany,
}

/// One correction per input. Only findings have one-based line numbers.
typedef ReportProblem = ({ReportIssue issue, int? line});

/// Strict UTF-8 bytes and .NET ReportDigest.Text control-character contract.
/// Dart UTF8 encoder would otherwise replace an isolated surrogate.
bool validReportText(String text, int limit) => _textIssue(text, limit) == null;

ReportIssue? _textIssue(String text, int limit) {
  if (text.length > limit) return ReportIssue.tooLong;
  if (text.trim().isEmpty) return ReportIssue.blank;
  final units = text.codeUnits;
  for (var i = 0; i < units.length; i++) {
    final u = units[i];
    if ((u < 32 && u != 9 && u != 10) || (u >= 127 && u <= 159)) {
      return ReportIssue.invalidCharacter;
    }
    if (u >= 0xd800 && u <= 0xdbff) {
      if (++i >= units.length || units[i] < 0xdc00 || units[i] > 0xdfff) {
        return ReportIssue.invalidCharacter;
      }
    } else if (u >= 0xdc00 && u <= 0xdfff) {
      return ReportIssue.invalidCharacter;
    }
  }
  return utf8.encode(text).length > limit ? ReportIssue.tooLong : null;
}

/// Immutable transient input bound to its original exact definition and
/// trusted authorization object. No constructor can import an old raw draft.
final class ReportDraft {
  ReportDraft._(
    this.definition,
    this.access,
    this.work,
    this.result,
    this.open,
    this.findings,
    Set<ReportInput> rejected,
  ) : rejected = Set.unmodifiable(rejected);
  factory ReportDraft.start(ReportDefinition d, ReportAccessSnapshot a) {
    if (!a.allows(d)) throw ArgumentError('Report unavailable');
    return ReportDraft._(d, a, '', '', OpenFindings.unspecified, '', {});
  }
  final ReportDefinition definition;
  final ReportAccessSnapshot access;
  final String work;
  final String result;
  final OpenFindings open;

  /// Separate lines are individual finding strings, without silent trim.
  final String findings;
  final Set<ReportInput> rejected;

  ReportDraft choose(OpenFindings mode) => mode == open
      ? this
      : ReportDraft._(
          definition,
          access,
          work,
          result,
          mode,
          '',
          {...rejected}..remove(ReportInput.findings),
        );
  ReportDraft edit(ReportInput field, String value) {
    if (field == ReportInput.findings && open != OpenFindings.findings) {
      return this;
    }
    if (value.length > reportInputLimit(field)) return reject(field);
    return ReportDraft._(
      definition,
      access,
      field == ReportInput.work ? value : work,
      field == ReportInput.result ? value : result,
      open,
      field == ReportInput.findings ? value : findings,
      {...rejected}..remove(field),
    );
  }

  ReportDraft reject(ReportInput field) => ReportDraft._(
    definition,
    access,
    work,
    result,
    open,
    findings,
    {...rejected, field},
  );
}

ReportProblem? _problem(ReportDraft? draft, ReportInput field) {
  if (draft == null) return (issue: ReportIssue.missing, line: null);
  if (draft.rejected.contains(field)) {
    return (issue: ReportIssue.rejected, line: null);
  }
  if (field == ReportInput.findings) {
    if (draft.open == OpenFindings.none) return null;
    if (draft.open == OpenFindings.unspecified) {
      return (issue: ReportIssue.missing, line: null);
    }
  }
  final value = switch (field) {
    ReportInput.work => draft.work,
    ReportInput.result => draft.result,
    ReportInput.findings => draft.findings,
  };
  if (value.isEmpty) return (issue: ReportIssue.missing, line: null);
  if (field != ReportInput.findings) {
    final issue = _textIssue(value, reportTextLimit);
    return issue == null ? null : (issue: issue, line: null);
  }
  final lines = value.split('\n');
  if (lines.length > reportFindingCount) {
    return (issue: ReportIssue.tooMany, line: null);
  }
  for (final (index, line) in lines.indexed) {
    final issue = _textIssue(line, reportFindingLimit);
    if (issue != null) return (issue: issue, line: index + 1);
  }
  return null;
}

/// Input progress never substitutes for the independent evidence check.
final class ReportFeedback {
  ReportFeedback._(ReportDraft? draft, this.allRequiredSelected)
    : problems = Map.unmodifiable({
        for (final field in ReportInput.values) field: ?_problem(draft, field),
      });

  final Map<ReportInput, ReportProblem> problems;
  final bool allRequiredSelected;

  int get validInputs => ReportInput.values.length - problems.length;

  ReportPreviewStatus get status {
    if (problems.values.any((p) => p.issue != ReportIssue.missing)) {
      return ReportPreviewStatus.invalid;
    }
    if (problems.isNotEmpty || !allRequiredSelected) {
      return ReportPreviewStatus.incomplete;
    }
    return ReportPreviewStatus.provisional;
  }
}

/// Return no field or evidence details outside the exact current snapshot.
ReportFeedback? reportFeedback(
  ReportDefinition d,
  ReportAccessSnapshot? a,
  ReportDraft? draft,
) {
  if (a == null ||
      !a.allows(d) ||
      (draft != null &&
          (!identical(draft.definition, d) || !identical(draft.access, a)))) {
    return null;
  }
  return ReportFeedback._(draft, a.allRequiredSelected(d));
}

ReportPreviewStatus previewReport(
  ReportDefinition d,
  ReportAccessSnapshot? a,
  ReportDraft? draft,
) => reportFeedback(d, a, draft)?.status ?? ReportPreviewStatus.blocked;
