import 'package:craftos_mobile/signatures/synthetic_signature.dart';
import 'package:flutter_test/flutter_test.dart';

String id(int n) => '00000000-0000-0000-0000-${n.toString().padLeft(12, '0')}';
SignatureScope scope({int branch = 3, int plan = 1}) => (
  tenantId: id(1),
  companyId: id(2),
  branchId: id(branch),
  userId: id(4),
  membershipId: id(5),
  customerId: id(6),
  projectId: id(7),
  planRevision: plan,
  taskId: id(8),
  packageId: id(9),
  orderId: id(10),
  siteId: id(11),
);
SignatureAssignment assignment({int branch = 3, int revision = 1}) => (
  scope: scope(branch: branch),
  employeeId: id(12),
  employeeRevision: 1,
  appointmentId: id(13),
  assignmentId: id(14),
  assignmentRevision: revision,
  allocationRevision: 1,
  teamId: null,
);
SyntheticSignatureDefinition definition({
  int branch = 3,
  int assignmentRevision = 1,
  int reportRevision = 1,
  int reportId = 15,
  String? digest,
}) => SyntheticSignatureDefinition(
  assignment: assignment(branch: branch, revision: assignmentRevision),
  report: (
    id: id(reportId),
    revision: reportRevision,
    digest: digest ?? 'a' * 64,
  ),
);
SyntheticSignatureAccess access(
  SyntheticSignatureDefinition d, {
  SignatureReportReference? currentReport,
  SignatureAssignment? currentAssignment,
  bool synthetic = true,
  bool personal = true,
  bool device = true,
  bool assigned = true,
  bool mayCapture = true,
}) => SyntheticSignatureAccess(
  definition: d,
  currentReport: currentReport ?? d.report,
  currentAssignment: currentAssignment ?? d.assignment,
  syntheticFixture: synthetic,
  personalSessionActive: personal,
  deviceAuthorized: device,
  assigned: assigned,
  mayCapturePreview: mayCapture,
);
const stroke = <SignaturePoint>[
  (x: 0, y: 0),
  (x: 1000, y: 2000),
  (x: 10000, y: 10000),
];
SyntheticSignatureDraft confirmed(
  SyntheticSignatureDefinition d,
  SyntheticSignatureAccess a,
) => SyntheticSignatureDraft.start(d, a)
    .choose(SyntheticSignerRole.customerTest)
    .beginStroke()
    .addStroke(stroke)
    .confirmPreview();
void main() {
  test('explicit synthetic role, nonempty valid stroke, active stroke and reconfirmation', () {
    final d = definition();
    final a = access(d);
    final empty = SyntheticSignatureDraft.start(d, a);
    expect(
      previewSignature(d, a, empty.confirmPreview()),
      SignaturePreviewStatus.incomplete,
    );
    final noRole = empty.beginStroke().addStroke(stroke).confirmPreview();
    expect(previewSignature(d, a, noRole), SignaturePreviewStatus.incomplete);
    final chosen = noRole.choose(SyntheticSignerRole.customerTest);
    expect(previewSignature(d, a, chosen), SignaturePreviewStatus.unconfirmed);
    final ready = chosen.confirmPreview();
    expect(previewSignature(d, a, ready), SignaturePreviewStatus.provisional);
    expect(
      previewSignature(
        d,
        a,
        ready.choose(SyntheticSignerRole.representativeTest),
      ),
      SignaturePreviewStatus.unconfirmed,
    );
    final drawing = ready.beginStroke();
    expect(
      previewSignature(d, a, drawing.confirmPreview()),
      SignaturePreviewStatus.incomplete,
    );
    expect(
      previewSignature(d, a, drawing.addStroke(stroke)),
      SignaturePreviewStatus.unconfirmed,
    );
    expect(previewSignature(d, a, ready), SignaturePreviewStatus.provisional);
    expect(
      previewSignature(d, a, ready.clear()),
      SignaturePreviewStatus.incomplete,
    );
    final cancelled = ready.cancel();
    expect(cancelled.strokes, isEmpty);
    expect(cancelled.role, isNull);
    expect(
      previewSignature(
        d,
        a,
        cancelled
            .choose(SyntheticSignerRole.customerTest)
            .beginStroke()
            .addStroke(stroke)
            .confirmPreview(),
      ),
      SignaturePreviewStatus.cancelled,
    );
  });
  test('bounded immutable strokes, dot, duplicate, invalid coordinates and full retry', () {
    final d = definition();
    final a = access(d);
    final old = confirmed(d, a);
    for (final invalid in <List<SignaturePoint>>[
      [],
      [(x: 1, y: 2)],
      [(x: 1, y: 2), (x: 1, y: 2)],
      [(x: -1, y: 1), (x: 2, y: 3)],
      [(x: 1, y: 2), (x: 10001, y: 0)],
      List.generate(129, (i) => (x: i, y: i)),
    ]) {
      final rejected = old.beginStroke().addStroke(invalid);
      expect(
        previewSignature(d, a, rejected.confirmPreview()),
        SignaturePreviewStatus.invalid,
      );
      expect(
        previewSignature(d, a, rejected.retryStroke()),
        SignaturePreviewStatus.incomplete,
      );
      expect(rejected.retryStroke().strokes, isEmpty);
    }
    final mutable = stroke.toList();
    final captured = old.beginStroke().addStroke(mutable);
    mutable.clear();
    expect(captured.strokes.last, stroke);
    expect(() => captured.strokes.clear(), throwsUnsupportedError);
    expect(() => captured.strokes.first.clear(), throwsUnsupportedError);
    var full = old;
    for (var i = 1; i < signatureStrokeMax; i++) {
      full = full.beginStroke().addStroke(stroke);
    }
    expect(full.strokes.length, signatureStrokeMax);
    expect(
      previewSignature(d, a, full.beginStroke()),
      SignaturePreviewStatus.invalid,
    );
    expect(
      previewSignature(d, a, old.beginStroke().rejectStroke()),
      SignaturePreviewStatus.invalid,
    );
    expect(
      previewSignature(d, a, old.addStroke(stroke)),
      SignaturePreviewStatus.invalid,
    );
  });
  test('exact current report revision digest and same assignment; never transfer old candidate', () {
    final old = definition();
    final a = access(old);
    final draft = confirmed(old, a);
    expect(
      previewSignature(old, access(old), draft),
      SignaturePreviewStatus.blocked,
    );
    for (final d in [
      definition(),
      definition(branch: 99),
      definition(assignmentRevision: 2),
      definition(reportRevision: 2),
      definition(reportId: 99),
      definition(digest: 'b' * 64),
    ]) {
      expect(
        previewSignature(d, access(d), draft),
        SignaturePreviewStatus.blocked,
      );
      expect(
        previewSignature(d, access(d), null),
        SignaturePreviewStatus.incomplete,
      );
    }
    for (final denied in [
      null,
      access(old, synthetic: false),
      access(old, personal: false),
      access(old, device: false),
      access(old, assigned: false),
      access(old, mayCapture: false),
      access(old, currentAssignment: assignment(branch: 99)),
      access(old, currentReport: definition(reportRevision: 2).report),
      access(old, currentReport: definition(digest: 'c' * 64).report),
    ]) {
      expect(
        previewSignature(old, denied, draft),
        SignaturePreviewStatus.blocked,
      );
      if (denied != null) {
        expect(
          () => SyntheticSignatureDraft.start(old, denied),
          throwsArgumentError,
        );
      }
    }
    expect(() => definition(reportRevision: 0), throwsArgumentError);
    expect(() => definition(digest: 'fake'), throwsArgumentError);
  });
}
