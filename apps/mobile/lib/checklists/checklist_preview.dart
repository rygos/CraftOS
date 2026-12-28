/// Isolated preview of the FieldService checklist contract (#308/#309).
///
/// The integrating feature must provide a *current*, independently authorized
/// snapshot. No object here grants authority, verifies document bytes, saves a
/// draft, or represents a server completion.
enum ChecklistKind { installation, inspection, maintenance }

enum ChecklistFieldKind { step, yesNo, number, text }

enum ChecklistPreviewStatus { blocked, invalid, incomplete, provisional }

typedef ChecklistScope = ({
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

typedef ChecklistVersion = ({
  ChecklistScope scope,
  String listId,
  int revision,
  String templateId,
  int templateRevision,
  ChecklistKind kind,
});

typedef ChecklistSheet = ({
  String documentId,
  String versionId,
  int version,
  String digest,
});

typedef ChecklistField = ({
  String id,
  String title,
  ChecklistFieldKind kind,
  bool required,
});

final _idPattern = RegExp(
  r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
);
bool _id(String id) =>
    id.length == 36 &&
    _idPattern.hasMatch(id) &&
    id != '00000000-0000-0000-0000-000000000000';
final _digestPattern = RegExp(r'^[0-9a-f]{64}$');

bool _validVersion(ChecklistVersion v) {
  final s = v.scope;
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
        v.listId,
        v.templateId,
      ].every(_id) &&
      s.planRevision > 0 &&
      v.revision > 0 &&
      v.templateRevision > 0;
}

final class ChecklistDefinition {
  ChecklistDefinition({
    required this.version,
    required Iterable<ChecklistField> fields,
    required Iterable<ChecklistSheet> sheets,
  }) : fields = List.unmodifiable(fields),
       sheets = List.unmodifiable(sheets) {
    if (!_validVersion(version) ||
        this.fields.isEmpty ||
        this.fields.length > 100 ||
        this.sheets.isEmpty ||
        this.sheets.length > 100 ||
        this.fields.any(
          (f) =>
              !_id(f.id) ||
              f.title.trim().isEmpty ||
              f.title.length > 200 ||
              f.title.contains('\u0000'),
        ) ||
        this.fields.map((f) => f.id).toSet().length != this.fields.length ||
        this.sheets.any(
          (s) =>
              !_id(s.documentId) ||
              !_id(s.versionId) ||
              s.version <= 0 ||
              s.digest.length != 64 ||
              !_digestPattern.hasMatch(s.digest),
        ) ||
        this.sheets.map((s) => s.documentId).toSet().length !=
            this.sheets.length ||
        this.sheets.map((s) => s.versionId).toSet().length !=
            this.sheets.length) {
      throw ArgumentError('Invalid checklist definition');
    }
  }
  final ChecklistVersion version;
  final List<ChecklistField> fields;
  final List<ChecklistSheet> sheets;
}

typedef ChecklistSheetAccess = ({
  ChecklistVersion version,
  ChecklistSheet sheet,
  bool released,
  bool mayRead,
});

/// One exact current bundle, not cached authorization. The future integrator
/// must validate assignment, session, rights, document content SHA-256 and
/// exact revisions server-side; on loss/change it must replace or clear this.
final class ChecklistAccessSnapshot {
  ChecklistAccessSnapshot({
    required this.definition,
    required this.assigned,
    required this.mayComplete,
    required Iterable<ChecklistSheetAccess> sheets,
  }) : sheets = List.unmodifiable(sheets);

  /// Identity binds this snapshot to the exact immutable definition object;
  /// even a same-version replacement cannot silently reuse the old access.
  final ChecklistDefinition definition;
  final bool assigned;
  final bool mayComplete;
  final List<ChecklistSheetAccess> sheets;

  bool allows(ChecklistDefinition requested) {
    if (!identical(definition, requested) ||
        !assigned ||
        !mayComplete ||
        sheets.length != requested.sheets.length) {
      return false;
    }
    final pending = requested.sheets.toSet();
    return sheets.every(
          (entry) =>
              entry.version == requested.version &&
              entry.released &&
              entry.mayRead &&
              pending.remove(entry.sheet),
        ) &&
        pending.isEmpty;
  }
}

sealed class ChecklistAnswer {
  const ChecklistAnswer();
}

/// A rejected oversized UI edit: never stores its contents or permits readiness.
final class ChecklistRejectedInput extends ChecklistAnswer {
  const ChecklistRejectedInput();
}

final class ChecklistFlag extends ChecklistAnswer {
  const ChecklistFlag(this.value);
  final bool value;
}

final class ChecklistNumber extends ChecklistAnswer {
  const ChecklistNumber(this.input);
  final String input;

  // Bound to exact System.Decimal range/scale; no floating-point rounding,
  // no thousands separators, exponent, special values or implicit zero.
  bool get valid {
    if (input.length > 31 ||
        !RegExp(r'^-?[0-9]+([.,][0-9]+)?$').hasMatch(input) ||
        input.endsWith('\n')) {
      return false;
    }
    final parts = input.replaceFirst('-', '').split(RegExp(r'[.,]'));
    final fraction = parts.length == 2 ? parts[1] : '';
    return fraction.length <= 28 &&
        BigInt.parse(parts[0] + fraction) <=
            BigInt.parse('79228162514264337593543950335');
  }
}

final class ChecklistText extends ChecklistAnswer {
  const ChecklistText(this.input);
  final String input;
  bool get valid =>
      input.length <= 1000 &&
      input.trim().isNotEmpty &&
      !input.contains('\u0000');
}

/// Transient draft belongs to exactly one authorized definition/snapshot
/// identity. Editing returns a new immutable value with the same binding;
/// there is deliberately no constructor accepting an unbound answer map.
final class ChecklistDraft {
  ChecklistDraft._(
    this.definition,
    this.access,
    Map<String, ChecklistAnswer> answers,
  ) : answers = Map.unmodifiable(answers);

  factory ChecklistDraft.start(
    ChecklistDefinition definition,
    ChecklistAccessSnapshot access,
  ) {
    if (!access.allows(definition)) {
      throw ArgumentError('Checklist is unavailable');
    }
    return ChecklistDraft._(definition, access, {});
  }

  final ChecklistDefinition definition;
  final ChecklistAccessSnapshot access;
  final Map<String, ChecklistAnswer> answers;

  ChecklistDraft withAnswer(String id, ChecklistAnswer? answer) {
    final next = Map<String, ChecklistAnswer>.of(answers);
    if (answer == null) {
      next.remove(id);
    } else {
      next[id] = answer;
    }
    return ChecklistDraft._(definition, access, next);
  }
}

/// A local diagnosis of one field, never an authorization or completion.
enum ChecklistFieldStatus {
  valid,
  missingRequired,
  optionalUnset,
  unfinishedStep,
  invalid,
}

typedef ChecklistFieldDiagnostic = ({
  ChecklistField field,
  ChecklistFieldStatus status,
});

/// This read-only summary deliberately contains no answer values. Blocked
/// reviews have no fields or counts, so stale definitions cannot leak progress.
final class ChecklistReview {
  ChecklistReview._(
    this.status,
    Iterable<ChecklistFieldDiagnostic> fields,
    this.unknownAnswerCount,
  ) : fields = List.unmodifiable(fields);

  final ChecklistPreviewStatus status;
  final List<ChecklistFieldDiagnostic> fields;
  final int? unknownAnswerCount;

  int? get requiredTotal => status == ChecklistPreviewStatus.blocked
      ? null
      : fields.where((item) => item.field.required).length;
  int? get requiredValid => status == ChecklistPreviewStatus.blocked
      ? null
      : fields
            .where(
              (item) =>
                  item.field.required && item.status == ChecklistFieldStatus.valid,
            )
            .length;
  int? get openSteps => status == ChecklistPreviewStatus.blocked
      ? null
      : fields
            .where((item) => item.status == ChecklistFieldStatus.unfinishedStep)
            .length;
  int? get invalidCount => status == ChecklistPreviewStatus.blocked
      ? null
      : unknownAnswerCount! +
            fields.where((item) => item.status == ChecklistFieldStatus.invalid).length;
}

/// One validation pass supplies both the canonical preview status and local
/// field diagnostics. No completion status, authority or submission function.
ChecklistReview reviewChecklist(
  ChecklistDefinition definition,
  ChecklistAccessSnapshot? access,
  ChecklistDraft? draft,
) {
  if (access == null ||
      !access.allows(definition) ||
      (draft != null &&
          (!identical(draft.definition, definition) ||
              !identical(draft.access, access)))) {
    return ChecklistReview._(ChecklistPreviewStatus.blocked, [], null);
  }

  final answers = draft?.answers ?? const <String, ChecklistAnswer>{};
  final ids = definition.fields.map((field) => field.id).toSet();
  final unknown = answers.keys.where((id) => !ids.contains(id)).length;
  final diagnostics = <ChecklistFieldDiagnostic>[];
  var invalid = unknown != 0;
  var incomplete = answers.isEmpty;

  for (final field in definition.fields) {
    final answer = answers[field.id];
    final ChecklistFieldStatus status;
    if (answer == null) {
      status = field.required
          ? ChecklistFieldStatus.missingRequired
          : ChecklistFieldStatus.optionalUnset;
    } else if (!(switch (field.kind) {
      ChecklistFieldKind.step || ChecklistFieldKind.yesNo =>
        answer is ChecklistFlag,
      ChecklistFieldKind.number => answer is ChecklistNumber && answer.valid,
      ChecklistFieldKind.text => answer is ChecklistText && answer.valid,
    })) {
      status = ChecklistFieldStatus.invalid;
    } else if (field.kind == ChecklistFieldKind.step &&
        answer is ChecklistFlag &&
        !answer.value) {
      status = ChecklistFieldStatus.unfinishedStep;
    } else {
      status = ChecklistFieldStatus.valid;
    }
    diagnostics.add((field: field, status: status));
    invalid = invalid || status == ChecklistFieldStatus.invalid;
    incomplete = incomplete ||
        status == ChecklistFieldStatus.missingRequired ||
        status == ChecklistFieldStatus.unfinishedStep;
  }

  return ChecklistReview._(
    invalid
        ? ChecklistPreviewStatus.invalid
        : incomplete
        ? ChecklistPreviewStatus.incomplete
        : ChecklistPreviewStatus.provisional,
    diagnostics,
    unknown,
  );
}

/// A stale draft cannot become locally ready against another definition or
/// authorization snapshot, even when field IDs happen to be identical.
ChecklistPreviewStatus previewChecklist(
  ChecklistDefinition definition,
  ChecklistAccessSnapshot? access,
  ChecklistDraft? draft,
) => reviewChecklist(definition, access, draft).status;
