/// Isolated synthetic capture only. No person name, real identity, signature
/// digest, timestamp, biometric pressure, file bytes or persistence. A future
/// authorized integrator must verify the actual immutable prepared report,
/// personal session/assignment and permission; these types grant no rights.
typedef SignatureScope = ({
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
typedef SignatureAssignment = ({
  SignatureScope scope,
  String employeeId,
  int employeeRevision,
  String appointmentId,
  String assignmentId,
  int assignmentRevision,
  int allocationRevision,
  String? teamId,
});
typedef SignatureReportReference = ({String id, int revision, String digest});
typedef SignaturePoint = ({int x, int y});

enum SyntheticSignerRole { customerTest, representativeTest }

enum SignaturePreviewStatus {
  blocked,
  cancelled,
  invalid,
  incomplete,
  unconfirmed,
  provisional,
}

const signatureCoordinateMax = 10000;
const signatureStrokeMax = 32;
const signaturePointMax = 128;
final _idPattern = RegExp(
  r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
);
final _digestPattern = RegExp(r'^[0-9a-f]{64}$');
bool _id(String id) =>
    id.length == 36 &&
    _idPattern.hasMatch(id) &&
    id != '00000000-0000-0000-0000-000000000000';
bool _validAssignment(SignatureAssignment a) {
  final s = a.scope;
  return [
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
        a.employeeId,
        a.appointmentId,
        a.assignmentId,
      ].every(_id) &&
      (a.teamId == null || _id(a.teamId!)) &&
      s.planRevision > 0 &&
      a.employeeRevision > 0 &&
      a.assignmentRevision > 0 &&
      a.allocationRevision > 0;
}

/// The exact *already prepared* report reference, not the local report draft
/// or a client-computed digest. Revision zero is not a prepared report.
final class SyntheticSignatureDefinition {
  SyntheticSignatureDefinition({
    required this.assignment,
    required this.report,
  }) {
    if (!_validAssignment(assignment) ||
        !_id(report.id) ||
        report.revision <= 0 ||
        report.digest.length != 64 ||
        !_digestPattern.hasMatch(report.digest)) {
      throw ArgumentError('Invalid prepared report reference');
    }
  }
  final SignatureAssignment assignment;
  final SignatureReportReference report;
}

/// Exact per-attempt trusted test-only authority. The integration must
/// independently verify the current immutable report (including its digest),
/// authorized personal/device/assignment context and synthetic fixture status.
final class SyntheticSignatureAccess {
  const SyntheticSignatureAccess({
    required this.definition,
    required this.currentReport,
    required this.currentAssignment,
    required this.syntheticFixture,
    required this.personalSessionActive,
    required this.deviceAuthorized,
    required this.assigned,
    required this.mayCapturePreview,
  });
  final SyntheticSignatureDefinition definition;
  final SignatureReportReference currentReport;
  final SignatureAssignment currentAssignment;
  final bool syntheticFixture;
  final bool personalSessionActive;
  final bool deviceAuthorized;
  final bool assigned;
  final bool mayCapturePreview;
  bool allows(SyntheticSignatureDefinition d) =>
      identical(definition, d) &&
      currentReport == d.report &&
      currentAssignment == d.assignment &&
      syntheticFixture &&
      personalSessionActive &&
      deviceAuthorized &&
      assigned &&
      mayCapturePreview;
}

bool validSignaturePoint(SignaturePoint p) =>
    p.x >= 0 &&
    p.x <= signatureCoordinateMax &&
    p.y >= 0 &&
    p.y <= signatureCoordinateMax;

bool _validStroke(List<SignaturePoint> points) =>
    points.length >= 2 &&
    points.length <= signaturePointMax &&
    points.every(validSignaturePoint) &&
    points.any((p) => p != points.first);

/// Bound immutable transient fixture. No API accepts a raw old stroke set or
/// changes original identity. Any stroke/role edit cancels prior confirmation.
final class SyntheticSignatureDraft {
  SyntheticSignatureDraft._(
    this.definition,
    this.access,
    this.role,
    List<List<SignaturePoint>> strokes,
    this.rejected,
    this.confirmed,
    this.cancelled,
    this.drawing,
  ) : strokes = List.unmodifiable(strokes);
  factory SyntheticSignatureDraft.start(
    SyntheticSignatureDefinition d,
    SyntheticSignatureAccess a,
  ) {
    if (!a.allows(d)) throw ArgumentError('Synthetic capture unavailable');
    return SyntheticSignatureDraft._(
      d,
      a,
      null,
      [],
      false,
      false,
      false,
      false,
    );
  }
  final SyntheticSignatureDefinition definition;
  final SyntheticSignatureAccess access;
  final SyntheticSignerRole? role;
  final List<List<SignaturePoint>> strokes;
  final bool rejected;
  final bool confirmed;
  final bool cancelled;
  final bool drawing;

  SyntheticSignatureDraft choose(SyntheticSignerRole next) =>
      cancelled || drawing || role == next
      ? this
      : SyntheticSignatureDraft._(
          definition,
          access,
          next,
          strokes,
          rejected,
          false,
          false,
          false,
        );
  SyntheticSignatureDraft beginStroke() {
    if (cancelled || rejected) return this;
    if (drawing || strokes.length >= signatureStrokeMax) return rejectStroke();
    return SyntheticSignatureDraft._(
      definition,
      access,
      role,
      strokes,
      false,
      false,
      false,
      true,
    );
  }

  SyntheticSignatureDraft addStroke(List<SignaturePoint> points) {
    if (cancelled || rejected) return this;
    if (!drawing ||
        strokes.length >= signatureStrokeMax ||
        !_validStroke(points)) {
      return rejectStroke();
    }
    return SyntheticSignatureDraft._(
      definition,
      access,
      role,
      [...strokes, List.unmodifiable(points)],
      false,
      false,
      false,
      false,
    );
  }

  SyntheticSignatureDraft rejectStroke() => cancelled
      ? this
      : SyntheticSignatureDraft._(
          definition,
          access,
          role,
          strokes,
          true,
          false,
          false,
          false,
        );
  SyntheticSignatureDraft retryStroke() => cancelled || !rejected
      ? this
      : SyntheticSignatureDraft._(
          definition,
          access,
          role,
          [],
          false,
          false,
          false,
          false,
        );
  SyntheticSignatureDraft clear() => cancelled
      ? this
      : SyntheticSignatureDraft._(
          definition,
          access,
          role,
          [],
          false,
          false,
          false,
          false,
        );
  SyntheticSignatureDraft cancel() => SyntheticSignatureDraft._(
    definition,
    access,
    null,
    [],
    false,
    false,
    true,
    false,
  );
  SyntheticSignatureDraft confirmPreview() =>
      cancelled || rejected || drawing || role == null || strokes.isEmpty
      ? this
      : SyntheticSignatureDraft._(
          definition,
          access,
          role,
          strokes,
          false,
          true,
          false,
          false,
        );
}

SignaturePreviewStatus previewSignature(
  SyntheticSignatureDefinition d,
  SyntheticSignatureAccess? a,
  SyntheticSignatureDraft? draft,
) {
  if (a == null ||
      !a.allows(d) ||
      (draft != null &&
          (!identical(draft.definition, d) || !identical(draft.access, a)))) {
    return SignaturePreviewStatus.blocked;
  }
  if (draft == null) return SignaturePreviewStatus.incomplete;
  if (draft.cancelled) return SignaturePreviewStatus.cancelled;
  if (draft.rejected) return SignaturePreviewStatus.invalid;
  if (draft.drawing || draft.role == null || draft.strokes.isEmpty) {
    return SignaturePreviewStatus.incomplete;
  }
  return draft.confirmed
      ? SignaturePreviewStatus.provisional
      : SignaturePreviewStatus.unconfirmed;
}
