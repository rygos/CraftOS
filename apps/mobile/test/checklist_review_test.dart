import 'package:craftos_mobile/checklists/checklist_preview.dart';
import 'package:flutter_test/flutter_test.dart';

import 'checklist_preview_test.dart' as fixture;

List<ChecklistFieldStatus> states(ChecklistReview review) =>
    review.fields.map((item) => item.status).toList();

ChecklistField optionalStep() => (
  id: fixture.id(22),
  title: 'Zusätzlicher Schritt',
  kind: ChecklistFieldKind.step,
  required: false,
);

void main() {
  test('diagnosis distinguishes missing required, optional, false, zero and open step', () {
    final d = fixture.definition(fields: [
      ...fixture.definition().fields,
      optionalStep(),
    ]);
    final a = fixture.access(d);
    final empty = reviewChecklist(d, a, null);
    expect(empty.status, ChecklistPreviewStatus.incomplete);
    expect(states(empty), [
      ChecklistFieldStatus.missingRequired,
      ChecklistFieldStatus.missingRequired,
      ChecklistFieldStatus.missingRequired,
      ChecklistFieldStatus.optionalUnset,
      ChecklistFieldStatus.optionalUnset,
    ]);
    expect(empty.requiredTotal, 3);
    expect(empty.requiredValid, 0);
    expect(empty.openSteps, 0);
    expect(empty.invalidCount, 0);

    final draft = fixture.validDraft(d, a);
    final ready = reviewChecklist(d, a, draft);
    expect(ready.status, ChecklistPreviewStatus.provisional);
    expect(ready.requiredValid, 3);
    expect(states(ready), [
      ChecklistFieldStatus.valid,
      ChecklistFieldStatus.valid,
      ChecklistFieldStatus.valid,
      ChecklistFieldStatus.optionalUnset,
      ChecklistFieldStatus.optionalUnset,
    ]);
    final open = reviewChecklist(
      d, a, draft.withAnswer(fixture.id(22), const ChecklistFlag(false)),
    );
    expect(open.status, ChecklistPreviewStatus.incomplete);
    expect(open.requiredValid, 3);
    expect(open.openSteps, 1);
    expect(open.fields.last.status, ChecklistFieldStatus.unfinishedStep);
    expect(previewChecklist(d, a, draft), ChecklistPreviewStatus.provisional);
  });

  test('invalid typed and oversized answers plus unknown IDs never inflate progress', () {
    final d = fixture.definition();
    final a = fixture.access(d);
    final draft = fixture.validDraft(d, a)
        .withAnswer(fixture.id(14), const ChecklistFlag(false))
        .withAnswer(fixture.id(16), const ChecklistRejectedInput())
        .withAnswer(fixture.id(17), const ChecklistText('   '))
        .withAnswer(fixture.id(99), const ChecklistFlag(true));
    final result = reviewChecklist(d, a, draft);
    expect(result.status, ChecklistPreviewStatus.invalid);
    expect(result.requiredTotal, 3);
    expect(result.requiredValid, 1);
    expect(result.invalidCount, 3);
    expect(result.unknownAnswerCount, 1);
    expect(result.openSteps, 1);
    expect(states(result), [
      ChecklistFieldStatus.unfinishedStep,
      ChecklistFieldStatus.valid,
      ChecklistFieldStatus.invalid,
      ChecklistFieldStatus.invalid,
    ]);
    expect(result.fields.map((item) => item.field.id), d.fields.map((f) => f.id));
    expect(previewChecklist(d, a, draft), result.status);
  });

  test('all optional with no answer remains incomplete; explicit valid answer can be provisional', () {
    final d = fixture.definition(fields: [optionalStep()]);
    final a = fixture.access(d);
    final empty = ChecklistDraft.start(d, a);
    expect(reviewChecklist(d, a, empty).status, ChecklistPreviewStatus.incomplete);
    expect(reviewChecklist(d, a, empty).requiredTotal, 0);
    final open = empty.withAnswer(fixture.id(22), const ChecklistFlag(false));
    expect(reviewChecklist(d, a, open).status, ChecklistPreviewStatus.incomplete);
    expect(reviewChecklist(d, a, open).openSteps, 1);
    final valid = empty.withAnswer(fixture.id(22), const ChecklistFlag(true));
    expect(reviewChecklist(d, a, valid).status, ChecklistPreviewStatus.provisional);
    expect(reviewChecklist(d, a, valid).requiredValid, 0);
  });

  test('blocked stale or revoked review has no field titles or counts', () {
    final d = fixture.definition();
    final a = fixture.access(d);
    final draft = fixture.validDraft(d, a);
    final replacement = fixture.definition();
    for (final (definition, access) in [
      (d, null),
      (d, fixture.access(d, mayComplete: false)),
      (d, fixture.access(d)),
      (replacement, fixture.access(replacement)),
      (replacement, a),
    ]) {
      final result = reviewChecklist(definition, access, draft);
      expect(result.status, ChecklistPreviewStatus.blocked);
      expect(result.fields, isEmpty);
      expect(result.requiredTotal, isNull);
      expect(result.requiredValid, isNull);
      expect(result.openSteps, isNull);
      expect(result.invalidCount, isNull);
      expect(result.unknownAnswerCount, isNull);
    }
    expect(() => reviewChecklist(d, a, draft).fields.clear(), throwsUnsupportedError);
  });

  test('hundred exact fields retain immutable template order and bounded counts', () {
    final fields = List.generate(100, (index) => (
      id: fixture.id(100 + index),
      title: 'Messwert ${index + 1}',
      kind: ChecklistFieldKind.number,
      required: index.isEven,
    ));
    final d = fixture.definition(fields: fields);
    final a = fixture.access(d);
    final draft = ChecklistDraft.start(d, a)
        .withAnswer(fields.first.id, const ChecklistNumber('0'))
        .withAnswer(fields.last.id, const ChecklistNumber('1e3'));
    final result = reviewChecklist(d, a, draft);
    expect(result.fields, hasLength(100));
    expect(result.fields.map((item) => item.field), fields);
    expect(result.status, ChecklistPreviewStatus.invalid);
    expect(result.requiredTotal, 50);
    expect(result.requiredValid, 1);
    expect(result.invalidCount, 1);
    expect(result.fields.last.status, ChecklistFieldStatus.invalid);
    expect(result.fields[1].status, ChecklistFieldStatus.optionalUnset);
    expect(result.fields[2].status, ChecklistFieldStatus.missingRequired);
  });
}
