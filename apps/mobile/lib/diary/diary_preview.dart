import '../reports/work_report_preview.dart'
    show ReportAssignment, validReportText;

// Only an isolated synthetic preview. No device grant, report permission,
// historical lookup, capture receipt, persistence, synchronization or digest.
// The actual diary head and day boundaries must come from an independently
// verified server-side adapter in a separately authorized future integration.
const diarySummaryLimit = 4096;
const diaryCauseLimit = 512;
const diaryImpactLimit = 1024;
const diaryObservationLimit = 64;
const diaryUtc7Limit = 28;
const _maxExactRevision = 9007199254740991;
final _uuidPattern = RegExp(
  r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
);
final _digestPattern = RegExp(r'^[0-9a-f]{64}$');
final _utc7Pattern = RegExp(
  r'^([0-9]{4})-([0-9]{2})-([0-9]{2})T([0-9]{2}):([0-9]{2}):([0-9]{2})\.([0-9]{7})Z$',
);
final _dayPattern = RegExp(r'^([0-9]{4})-([0-9]{2})-([0-9]{2})$');
final _epochTicks = BigInt.parse('621355968000000000');
final _ticksPerMillisecond = BigInt.from(10000);
final _ticksPerHour = BigInt.from(36000000000);

bool _id(String value) =>
    value.length == 36 &&
    _uuidPattern.hasMatch(value) &&
    value != '00000000-0000-0000-0000-000000000000';
bool _revision(int value) => value > 0 && value <= _maxExactRevision;

bool _assignment(ReportAssignment value) {
  final scope = value.scope;
  return [
        scope.tenantId,
        scope.companyId,
        scope.branchId,
        scope.userId,
        scope.membershipId,
        scope.customerId,
        scope.projectId,
        scope.taskId,
        scope.packageId,
        scope.orderId,
        scope.siteId,
        value.employeeId,
        value.appointmentId,
        value.assignmentId,
      ].every(_id) &&
      (value.teamId == null || _id(value.teamId!)) &&
      [
        scope.planRevision,
        value.employeeRevision,
        value.assignmentRevision,
        value.allocationRevision,
      ].every(_revision);
}

/// This is a diary head, not a WorkReport head or a signature target.
final class DiaryHead {
  const DiaryHead({
    required this.id,
    required this.expectedRevision,
    required this.previousDigest,
  });
  final String id;
  final int expectedRevision;
  final String? previousDigest;

  bool get valid =>
      _id(id) &&
      expectedRevision >= 0 &&
      expectedRevision <= _maxExactRevision &&
      (expectedRevision == 0
          ? previousDigest == null
          : previousDigest != null &&
                previousDigest!.length == 64 &&
                _digestPattern.hasMatch(previousDigest!));

  bool matches(DiaryHead other) =>
      id == other.id &&
      expectedRevision == other.expectedRevision &&
      previousDigest == other.previousDigest;
}

// Parse only canonical UTC with all seven fractional digits. DateTime is used
// solely to validate the whole-second calendar components; BigInt preserves
// the seventh digit and the server's 100 ns comparison semantics. No local
// clock, device timezone, rounding, DST inference or implicit normalization.
final class DiaryUtcInstant implements Comparable<DiaryUtcInstant> {
  const DiaryUtcInstant._(this.wire, this.ticks);
  final String wire;
  final BigInt ticks;

  static DiaryUtcInstant? tryParse(String value) {
    if (value.length != diaryUtc7Limit) return null;
    final match = _utc7Pattern.firstMatch(value);
    if (match == null || match.end != value.length) return null;
    final year = int.parse(match.group(1)!);
    final month = int.parse(match.group(2)!);
    final day = int.parse(match.group(3)!);
    final hour = int.parse(match.group(4)!);
    final minute = int.parse(match.group(5)!);
    final second = int.parse(match.group(6)!);
    if (year < 1999 || year > 2200) return null;
    final date = DateTime.utc(year, month, day, hour, minute, second);
    if (date.year != year ||
        date.month != month ||
        date.day != day ||
        date.hour != hour ||
        date.minute != minute ||
        date.second != second) {
      return null;
    }
    return DiaryUtcInstant._(
      value,
      _epochTicks +
          BigInt.from(date.millisecondsSinceEpoch) * _ticksPerMillisecond +
          BigInt.parse(match.group(7)!),
    );
  }

  @override
  int compareTo(DiaryUtcInstant other) => ticks.compareTo(other.ticks);
}

/// Independently supplied synthetic Berlin day and its exact UTC bounds.
/// Reject inconsistent fixture dates. Matching the calendar rule never
/// establishes the authority of the supplied day or its assignment.
final class DiaryDayWindow {
  factory DiaryDayWindow({
    required String day,
    required String startUtc,
    required String endUtc,
  }) {
    final date = _dayPattern.firstMatch(day);
    final start = DiaryUtcInstant.tryParse(startUtc);
    final end = DiaryUtcInstant.tryParse(endUtc);
    if (day.length != 10 ||
        date == null ||
        date.end != day.length ||
        start == null ||
        end == null ||
        start.compareTo(end) >= 0) {
      throw ArgumentError('Invalid diary day window');
    }
    final year = int.parse(date.group(1)!);
    final month = int.parse(date.group(2)!);
    final number = int.parse(date.group(3)!);
    final midnight = DateTime.utc(year, month, number);
    if (year < 2000 ||
        year > 2199 ||
        midnight.year != year ||
        midnight.month != month ||
        midnight.day != number) {
      throw ArgumentError('Invalid diary date');
    }
    if (start.ticks != _berlinMidnight(midnight) ||
        end.ticks != _berlinMidnight(midnight.add(const Duration(days: 1)))) {
      throw ArgumentError('Invalid diary day boundaries');
    }
    return DiaryDayWindow._(day, start, end);
  }

  // Synthetic 2000–2199 pilot only. Both EU changes happen after
  // midnight on the last Sunday, so that midnight still uses the old offset.
  // Check both supplied bounds independently, never assume a 24-hour day.
  static BigInt _berlinMidnight(DateTime date) {
    DateTime lastSunday(int month) {
      final last = DateTime.utc(date.year, month + 1, 0);
      return last.subtract(Duration(days: last.weekday % DateTime.daysPerWeek));
    }

    final summer = date.isAfter(lastSunday(DateTime.march)) &&
        !date.isAfter(lastSunday(DateTime.october));
    return _epochTicks +
        BigInt.from(date.millisecondsSinceEpoch) * _ticksPerMillisecond -
        _ticksPerHour * BigInt.from(summer ? 2 : 1);
  }

  const DiaryDayWindow._(this.day, this.start, this.end);
  final String day;
  final DiaryUtcInstant start, end;

  bool matches(DiaryDayWindow other) =>
      day == other.day &&
      start.ticks == other.start.ticks &&
      end.ticks == other.end.ticks;

  bool contains(DiaryUtcInstant from, DiaryUtcInstant until) =>
      from.compareTo(until) < 0 &&
      start.compareTo(from) <= 0 &&
      until.compareTo(end) <= 0;
}

enum DiaryWeather { unknown, manualUnconfirmed }

const diaryWeatherLimit = 512;

enum DiaryWeatherField { observedUtc, description }

/// Transient inputs only. The source is always manual and unconfirmed.
final class DiaryWeatherInput {
  const DiaryWeatherInput._({
    this.siteId,
    this.observedUtc = '',
    this.description = '',
    this.rejectedTime = false,
    this.rejectedDescription = false,
  });

  final String? siteId;
  final String observedUtc;
  final String description;
  final bool rejectedTime;
  final bool rejectedDescription;

  DiaryWeatherInput _edit(DiaryWeatherField field, String? value) {
    if (siteId == null) return this;
    final time = field == DiaryWeatherField.observedUtc;
    final rejected = value == null ||
        value.length > (time ? diaryUtc7Limit : diaryWeatherLimit);
    return DiaryWeatherInput._(
      siteId: siteId,
      observedUtc: time && !rejected ? value : observedUtc,
      description: !time && !rejected ? value : description,
      rejectedTime: time ? rejected : rejectedTime,
      rejectedDescription: time ? rejectedDescription : rejected,
    );
  }

  bool _matches(DiaryPreviewDefinition definition) {
    final instant = DiaryUtcInstant.tryParse(observedUtc);
    return siteId == definition.assignment.scope.siteId &&
        !rejectedTime &&
        !rejectedDescription &&
        instant != null &&
        definition.window.start.compareTo(instant) <= 0 &&
        instant.compareTo(definition.window.end) < 0 &&
        validReportText(description, diaryWeatherLimit);
  }
}

enum DiaryPreviewStatus { blocked, invalid, incomplete, provisional }
enum DiaryObstructionChoice { unspecified, none, observations }
enum DiaryObservationInput { start, end, cause, impact }

int diaryObservationInputLimit(DiaryObservationInput field) => switch (field) {
  DiaryObservationInput.start || DiaryObservationInput.end => diaryUtc7Limit,
  DiaryObservationInput.cause => diaryCauseLimit,
  DiaryObservationInput.impact => diaryImpactLimit,
};

final class DiaryPreviewDefinition {
  DiaryPreviewDefinition({
    required this.assignment,
    required this.head,
    required this.window,
  }) {
    if (!_assignment(assignment) || !head.valid) {
      throw ArgumentError('Invalid diary preview definition');
    }
  }
  final ReportAssignment assignment;
  final DiaryHead head;
  final DiaryDayWindow window;
  DiaryWeather get weather => DiaryWeather.unknown;
}

/// Independent current synthetic fixture, not a permission or a DTO parser.
/// Exact values AND the original definition identity must match. A fresh
/// basis object invalidates any draft bound to an earlier one.
final class DiaryPreviewBasis {
  const DiaryPreviewBasis({
    required this.definition,
    required this.assignment,
    required this.head,
    required this.window,
    required this.syntheticFixture,
  });
  final DiaryPreviewDefinition definition;
  final ReportAssignment assignment;
  final DiaryHead head;
  final DiaryDayWindow window;
  final bool syntheticFixture;

  bool allows(DiaryPreviewDefinition value) =>
      syntheticFixture &&
      identical(definition, value) &&
      assignment == value.assignment &&
      head.valid &&
      head.matches(value.head) &&
      window.matches(value.window);
}

/// An ephemeral row key is local to the draft, never a document, observation
/// or operation UUID. It is not reused after a row has been removed.
final class DiaryObservationDraft {
  DiaryObservationDraft._(
    this.rowKey,
    Map<DiaryObservationInput, String> values,
    Set<DiaryObservationInput> rejected,
  ) : values = Map.unmodifiable(values),
      rejected = Set.unmodifiable(rejected);
  final int rowKey;
  final Map<DiaryObservationInput, String> values;
  final Set<DiaryObservationInput> rejected;

  String value(DiaryObservationInput field) => values[field] ?? '';

  DiaryObservationDraft _edit(DiaryObservationInput field, String text) =>
      text.length > diaryObservationInputLimit(field)
      ? _reject(field)
      : DiaryObservationDraft._(
          rowKey,
          {...values, field: text},
          {...rejected}..remove(field),
        );

  DiaryObservationDraft _reject(DiaryObservationInput field) =>
      DiaryObservationDraft._(rowKey, values, {...rejected, field});
}

final class DiaryPreviewDraft {
  DiaryPreviewDraft._(
    this.definition,
    this.basis,
    this.summary,
    this.rejectedSummary,
    this.weatherInput,
    this.choice,
    List<DiaryObservationDraft> rows,
    this._nextKey,
  ) : rows = List.unmodifiable(rows);

  factory DiaryPreviewDraft.start(
    DiaryPreviewDefinition definition,
    DiaryPreviewBasis basis,
  ) {
    if (!basis.allows(definition)) {
      throw ArgumentError('Diary preview unavailable');
    }
    return DiaryPreviewDraft._(
      definition,
      basis,
      '',
      false,
      const DiaryWeatherInput._(),
      DiaryObstructionChoice.unspecified,
      [],
      0,
    );
  }
  final DiaryPreviewDefinition definition;
  final DiaryPreviewBasis basis;
  final String summary;
  final bool rejectedSummary;
  final DiaryWeatherInput weatherInput;

  DiaryWeather get weather => weatherInput._matches(definition)
      ? DiaryWeather.manualUnconfirmed
      : definition.weather;

  DiaryPreviewDraft beginWeather(String siteId) =>
      weatherInput.siteId == null && siteId == definition.assignment.scope.siteId
          ? _copy(weatherInput: DiaryWeatherInput._(siteId: siteId))
          : this;

  DiaryPreviewDraft editWeather(DiaryWeatherField field, String value) =>
      _copy(weatherInput: weatherInput._edit(field, value));

  DiaryPreviewDraft rejectWeather(DiaryWeatherField field) =>
      _copy(weatherInput: weatherInput._edit(field, null));

  DiaryPreviewDraft clearWeather() =>
      _copy(weatherInput: const DiaryWeatherInput._());

  final DiaryObstructionChoice choice;
  final List<DiaryObservationDraft> rows;
  final int _nextKey;

  DiaryPreviewDraft _copy({
    String? summary,
    bool? rejectedSummary,
    DiaryWeatherInput? weatherInput,
    DiaryObstructionChoice? choice,
    List<DiaryObservationDraft>? rows,
    int? nextKey,
  }) => DiaryPreviewDraft._(
    definition,
    basis,
    summary ?? this.summary,
    rejectedSummary ?? this.rejectedSummary,
    weatherInput ?? this.weatherInput,
    choice ?? this.choice,
    rows ?? this.rows,
    nextKey ?? _nextKey,
  );

  DiaryPreviewDraft editSummary(String value) => value.length > diarySummaryLimit
      ? rejectSummary()
      : _copy(summary: value, rejectedSummary: false);

  DiaryPreviewDraft rejectSummary() => _copy(rejectedSummary: true);

  DiaryPreviewDraft choose(DiaryObstructionChoice value) => value == choice
      ? this
      : _copy(choice: value, rows: []);

  bool get canAdd =>
      choice == DiaryObstructionChoice.observations &&
      rows.length < diaryObservationLimit &&
      _nextKey < _maxExactRevision;

  DiaryPreviewDraft add() => !canAdd
      ? this
      : _copy(
          rows: [...rows, DiaryObservationDraft._(_nextKey, {}, {})],
          nextKey: _nextKey + 1,
        );

  DiaryPreviewDraft remove(int rowKey) =>
      _copy(rows: rows.where((row) => row.rowKey != rowKey).toList());

  DiaryPreviewDraft _change(
    int rowKey,
    DiaryObservationDraft Function(DiaryObservationDraft) mutate,
  ) {
    if (choice != DiaryObstructionChoice.observations ||
        !rows.any((row) => row.rowKey == rowKey)) {
      return this;
    }
    return _copy(
      rows: [
        for (final row in rows) row.rowKey == rowKey ? mutate(row) : row,
      ],
    );
  }

  DiaryPreviewDraft edit(
    int rowKey,
    DiaryObservationInput field,
    String value,
  ) => _change(rowKey, (row) => row._edit(field, value));

  DiaryPreviewDraft reject(int rowKey, DiaryObservationInput field) =>
      _change(rowKey, (row) => row._reject(field));
}

DiaryPreviewStatus previewDiary(
  DiaryPreviewDefinition definition,
  DiaryPreviewBasis? basis,
  DiaryPreviewDraft? draft,
) {
  if (basis == null ||
      !basis.allows(definition) ||
      (draft != null &&
          (!identical(draft.definition, definition) ||
              !identical(draft.basis, basis)))) {
    return DiaryPreviewStatus.blocked;
  }
  if (draft == null) return DiaryPreviewStatus.incomplete;
  if (draft.rejectedSummary ||
      (draft.summary.isNotEmpty &&
          !validReportText(draft.summary, diarySummaryLimit)) ||
      draft.rows.length > diaryObservationLimit) {
    return DiaryPreviewStatus.invalid;
  }
  var incomplete =
      draft.summary.isEmpty ||
      draft.choice == DiaryObstructionChoice.unspecified ||
      (draft.choice == DiaryObstructionChoice.observations &&
          draft.rows.isEmpty);
  for (final row in draft.rows) {
    if (row.rejected.isNotEmpty) return DiaryPreviewStatus.invalid;
    final start = row.value(DiaryObservationInput.start);
    final end = row.value(DiaryObservationInput.end);
    final cause = row.value(DiaryObservationInput.cause);
    final impact = row.value(DiaryObservationInput.impact);
    final from = DiaryUtcInstant.tryParse(start);
    final until = DiaryUtcInstant.tryParse(end);
    if ((start.isNotEmpty && from == null) ||
        (end.isNotEmpty && until == null) ||
        (from != null &&
            (from.compareTo(definition.window.start) < 0 ||
                from.compareTo(definition.window.end) >= 0)) ||
        (until != null &&
            (until.compareTo(definition.window.start) <= 0 ||
                until.compareTo(definition.window.end) > 0)) ||
        (from != null &&
            until != null &&
            !definition.window.contains(from, until)) ||
        (cause.isNotEmpty && !validReportText(cause, diaryCauseLimit)) ||
        (impact.isNotEmpty && !validReportText(impact, diaryImpactLimit))) {
      return DiaryPreviewStatus.invalid;
    }
    if (start.isEmpty || end.isEmpty || cause.isEmpty || impact.isEmpty) {
      incomplete = true;
    }
  }
  // Overlaps are separate observations. Never add, infer or credit durations.
  return incomplete
      ? DiaryPreviewStatus.incomplete
      : DiaryPreviewStatus.provisional;
}
