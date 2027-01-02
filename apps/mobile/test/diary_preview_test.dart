import 'package:craftos_mobile/diary/diary_preview.dart';
import 'package:craftos_mobile/reports/work_report_preview.dart'
    show ReportAssignment;
import 'package:flutter_test/flutter_test.dart';

String id(int n) => '00000000-0000-0000-0000-${n.toString().padLeft(12, '0')}';

ReportAssignment assignment({
  int tenant = 1,
  int company = 2,
  int branch = 3,
  int user = 4,
  int membership = 5,
  int customer = 6,
  int project = 7,
  int plan = 8,
  int task = 9,
  int package = 15,
  int order = 10,
  int site = 11,
  int employee = 12,
  int employeeRevision = 1,
  int appointment = 13,
  int assignmentId = 14,
  int assignmentRevision = 1,
  int allocationRevision = 1,
  int? team,
}) => (
  scope: (
    tenantId: id(tenant),
    companyId: id(company),
    branchId: id(branch),
    userId: id(user),
    membershipId: id(membership),
    customerId: id(customer),
    projectId: id(project),
    planRevision: plan,
    taskId: id(task),
    packageId: id(package),
    orderId: id(order),
    siteId: id(site),
  ),
  employeeId: id(employee),
  employeeRevision: employeeRevision,
  appointmentId: id(appointment),
  assignmentId: id(assignmentId),
  assignmentRevision: assignmentRevision,
  allocationRevision: allocationRevision,
  teamId: team == null ? null : id(team),
);

DiaryHead head({int revision = 0, int diary = 16}) => DiaryHead(
  id: id(diary),
  expectedRevision: revision,
  previousDigest: revision == 0 ? null : 'a' * 64,
);

DiaryDayWindow day({
  String date = '2026-12-24',
  String start = '2026-12-23T23:00:00.0000000Z',
  String end = '2026-12-24T23:00:00.0000000Z',
}) => DiaryDayWindow(day: date, startUtc: start, endUtc: end);

DiaryPreviewDefinition definition({
  ReportAssignment? owner,
  DiaryHead? expected,
  DiaryDayWindow? window,
}) => DiaryPreviewDefinition(
  assignment: owner ?? assignment(),
  head: expected ?? head(),
  window: window ?? day(),
);

DiaryPreviewBasis basis(
  DiaryPreviewDefinition d, {
  DiaryPreviewDefinition? forDefinition,
  ReportAssignment? owner,
  DiaryHead? expected,
  DiaryDayWindow? window,
  bool synthetic = true,
}) => DiaryPreviewBasis(
  definition: forDefinition ?? d,
  assignment: owner ?? d.assignment,
  head: expected ?? d.head,
  window: window ?? d.window,
  syntheticFixture: synthetic,
);

DiaryPreviewDraft observation(
  DiaryPreviewDraft draft,
  int key,
  String start,
  String end,
  String cause,
  String impact,
) => draft
    .edit(key, DiaryObservationInput.start, start)
    .edit(key, DiaryObservationInput.end, end)
    .edit(key, DiaryObservationInput.cause, cause)
    .edit(key, DiaryObservationInput.impact, impact);

DiaryPreviewDraft heating(
  DiaryPreviewDefinition d,
  DiaryPreviewBasis a,
) {
  final draft = DiaryPreviewDraft.start(d, a)
      .editSummary('Synthetische Heizungsstörung')
      .choose(DiaryObstructionChoice.observations)
      .add()
      .add();
  return observation(
    observation(
      draft,
      draft.rows[0].rowKey,
      '2026-12-24T07:00:00.0000000Z',
      '2026-12-24T08:00:00.0000000Z',
      'Zugang gesperrt',
      'Montagebeginn verzögert',
    ),
    draft.rows[1].rowKey,
    '2026-12-24T07:30:00.0000000Z',
    '2026-12-24T08:15:00.0000000Z',
    'Baustrom fehlt',
    'Prüfung verzögert',
  );
}

void main() {
  test('manual weather requires the displayed site, exact instant and description', () {
    final d = definition();
    final a = basis(d);
    final ready = heating(d, a);
    const time = DiaryWeatherField.observedUtc;
    const text = DiaryWeatherField.description;
    expect(ready.weather, DiaryWeather.unknown);
    expect(ready.beginWeather(d.assignment.scope.branchId), same(ready));
    expect(ready.editWeather(text, 'Wind').weatherInput.description, isEmpty);
    final started = ready.beginWeather(d.assignment.scope.siteId);
    expect(started.weatherInput.observedUtc, isEmpty);
    expect(started.weatherInput.description, isEmpty);
    final timed = started.editWeather(time, d.window.start.wire);
    final valid = timed.editWeather(text, 'Leichter Regen');
    expect(valid.weather, DiaryWeather.manualUnconfirmed);
    expect(valid.weatherInput.siteId, d.assignment.scope.siteId);
    expect(valid.weatherInput.observedUtc, d.window.start.wire);
    expect(valid.weatherInput.description, 'Leichter Regen');
    const padded = ' \uFEFFWind\uFEFF ';
    final unchanged = timed.editWeather(text, padded);
    expect(unchanged.weather, DiaryWeather.manualUnconfirmed);
    expect(unchanged.weatherInput.description, padded);
    expect(valid.editSummary('Neu').choose(DiaryObstructionChoice.none).weather,
        DiaryWeather.manualUnconfirmed);
    expect(valid.clearWeather().weatherInput.siteId, isNull);
    expect(valid.clearWeather().weather, DiaryWeather.unknown);
    expect(valid.weather, DiaryWeather.manualUnconfirmed);
    expect(ready.weatherInput.siteId, isNull);
    expect(previewDiary(d, a, valid), DiaryPreviewStatus.provisional);
    expect(previewDiary(d, null, valid), DiaryPreviewStatus.blocked);
    expect(previewDiary(d, basis(d), valid), DiaryPreviewStatus.blocked);
    expect(previewDiary(d, basis(d, owner: assignment(site: 90)), valid),
        DiaryPreviewStatus.blocked);
  });

  test('unusable weather leaves the draft editable and unknown without stale values', () {
    final d = definition();
    final a = basis(d);
    const time = DiaryWeatherField.observedUtc;
    const text = DiaryWeatherField.description;
    final started = heating(d, a).beginWeather(d.assignment.scope.siteId);
    final valid = started
        .editWeather(time, '2026-12-24T22:59:59.9999999Z')
        .editWeather(text, 'ä' * 256);
    expect(valid.weather, DiaryWeather.manualUnconfirmed);
    for (final rejected in [
      started,
      started.editWeather(text, 'Sonne'),
      started.editWeather(time, d.window.start.wire),
      for (final value in [
        '2026-12-23T22:59:59.9999999Z',
        d.window.end.wire,
        '2026-12-24T10:00:00',
        '2026-12-24T10:00:00.000000Z',
        '2026-12-24T10:00:00.00000000Z',
      ]) valid.editWeather(time, value),
      for (final value in [
        '', ' ', '\uFEFF', ' \uFEFF ', '\u00A0\uFEFF\t\uFEFF\u3000',
        'Wind\u0000', '\ud800', 'ä' * 257, 'a' * 513,
      ])
        valid.editWeather(text, value),
      valid.rejectWeather(time).editWeather(text, 'Sonne'),
      valid.rejectWeather(text).editWeather(time, d.window.start.wire),
    ]) {
      expect(rejected.weather, DiaryWeather.unknown);
      expect(previewDiary(d, a, rejected.editSummary('Weiter')),
          DiaryPreviewStatus.provisional);
    }
    expect(valid.rejectWeather(time).editWeather(time, d.window.start.wire).weather,
        DiaryWeather.manualUnconfirmed);
  });

  test('UTC7 preserves one 100 ns tick; rejects rounding, normalization and local time', () {
    final a = DiaryUtcInstant.tryParse('2026-12-24T07:00:00.0000000Z')!;
    final b = DiaryUtcInstant.tryParse('2026-12-24T07:00:00.0000001Z')!;
    final c = DiaryUtcInstant.tryParse('2026-12-24T07:00:00.9999999Z')!;
    final d = DiaryUtcInstant.tryParse('2026-12-24T07:00:01.0000000Z')!;
    expect(a.ticks, BigInt.parse('639336924000000000'));
    expect(b.ticks - a.ticks, BigInt.one);
    expect(d.ticks - c.ticks, BigInt.one);
    expect(b.compareTo(a), greaterThan(0));
    expect(b.wire, '2026-12-24T07:00:00.0000001Z');
    expect(DiaryUtcInstant.tryParse('2024-02-29T00:00:00.0000000Z'), isNotNull);
    for (final value in [
      '2026-12-24T07:00:00.000000Z',
      '2026-12-24T07:00:00.00000001Z',
      '2026-12-24T07:00:00.0000000',
      '2026-12-24T07:00:00.0000000+01:00',
      '2026-02-30T00:00:00.0000000Z',
      '2026-12-24T24:00:00.0000000Z',
      '2026-12-24T07:60:00.0000000Z',
      '2026-12-24T07:00:60.0000000Z',
      '2026-00-24T07:00:00.0000000Z',
      '1998-12-31T23:00:00.0000000Z',
      '2201-01-01T00:00:00.0000000Z',
      '2026-12-24T07:00:00.0000000Z\n',
      '2026-12-24t07:00:00.0000000Z',
    ]) {
      expect(DiaryUtcInstant.tryParse(value), isNull, reason: value);
    }
  });

  test('only the Berlin midnight pair fits a supplied synthetic date', () {
    String utc7(DateTime instant) =>
        instant.toIso8601String().replaceFirst('.000Z', '.0000000Z');

    // Hours east of UTC at this midnight and the following one.
    for (final (date, first, next) in [
      ('2000-01-01', 1, 1),
      ('2024-02-29', 1, 1),
      ('2026-03-28', 1, 1),
      ('2026-03-29', 1, 2),
      ('2026-03-30', 2, 2),
      ('2026-07-01', 2, 2),
      ('2026-10-24', 2, 2),
      ('2026-10-25', 2, 1),
      ('2026-10-26', 1, 1),
      ('2026-12-24', 1, 1),
      ('2030-03-31', 1, 2),
      ('2032-10-31', 2, 1),
      ('2199-12-31', 1, 1),
    ]) {
      final midnight = DateTime.parse('${date}T00:00:00Z');
      for (final start in [1, 2]) {
        for (final end in [1, 2]) {
          DiaryDayWindow supplied() => day(
            date: date,
            start: utc7(midnight.subtract(Duration(hours: start))),
            end: utc7(midnight.add(Duration(hours: 24 - end))),
          );
          if (start != first || end != next) {
            expect(supplied, throwsArgumentError, reason: '$date +$start/+$end');
            continue;
          }
          final d = definition(window: supplied());
          final a = basis(d, window: supplied());
          final draft = DiaryPreviewDraft.start(d, a)
              .editSummary('Synthetischer Prüftag')
              .choose(DiaryObstructionChoice.none);
          expect(previewDiary(d, a, draft), DiaryPreviewStatus.provisional);
        }
      }
    }
  });

  test('supplied Berlin 23/25 hour days and distinct autumn UTC times', () {
    final spring = day(
      date: '2026-03-29',
      start: '2026-03-28T23:00:00.0000000Z',
      end: '2026-03-29T22:00:00.0000000Z',
    );
    final fall = day(
      date: '2026-10-25',
      start: '2026-10-24T22:00:00.0000000Z',
      end: '2026-10-25T23:00:00.0000000Z',
    );
    final hourTicks = BigInt.from(36000000000);
    expect(spring.end.ticks - spring.start.ticks, hourTicks * BigInt.from(23));
    expect(fall.end.ticks - fall.start.ticks, hourTicks * BigInt.from(25));
    final first = DiaryUtcInstant.tryParse('2026-10-25T00:30:00.0000000Z')!;
    final second = DiaryUtcInstant.tryParse('2026-10-25T01:30:00.0000000Z')!;
    expect(second.ticks - first.ticks, hourTicks);
    final d = definition(window: fall);
    final a = basis(d);
    final draft = DiaryPreviewDraft.start(d, a)
        .editSummary('Zwei getrennte lokale 02:30-Vorkommen')
        .choose(DiaryObstructionChoice.observations)
        .add()
        .add();
    final ready = observation(
      observation(
        draft, 0,
        first.wire, '2026-10-25T00:45:00.0000000Z',
        'Zugang', 'Wartezeit',
      ),
      1, second.wire, '2026-10-25T01:45:00.0000000Z',
      'Baustrom', 'Prüfung',
    );
    expect(previewDiary(d, a, ready), DiaryPreviewStatus.provisional);
    expect(ready.rows[0].value(DiaryObservationInput.start), first.wire);
    expect(ready.rows[1].value(DiaryObservationInput.start), second.wire);
    for (final invalid in [
      () => day(date: '2026-02-30'),
      () => day(date: '1999-12-24'),
      () => day(date: '2200-12-24'),
      // A wrong offset for the same date is now rejected before basis comparison.
      () => day(start: '2026-12-23T22:00:00.0000000Z'),
      () => day(start: '2026-12-24T00:00:00.0000000Z'),
      () => day(start: '2026-12-23T23:00:00.0000001Z'),
      () => day(end: '2026-12-25T23:00:00.0000000Z'),
    ]) {
      expect(invalid, throwsArgumentError);
    }
  });

  test('two overlapping heating observations remain separate and weather unknown', () {
    final d = definition();
    final a = basis(d);
    final draft = heating(d, a);
    expect(previewDiary(d, a, draft), DiaryPreviewStatus.provisional);
    expect(d.weather, DiaryWeather.unknown);
    expect(draft.rows, hasLength(2));
    expect(draft.rows[0].rowKey, isNot(draft.rows[1].rowKey));
    expect(draft.rows[0].value(DiaryObservationInput.cause), 'Zugang gesperrt');
    expect(draft.rows[1].value(DiaryObservationInput.cause), 'Baustrom fehlt');
    expect(
      DiaryUtcInstant.tryParse(draft.rows[1].value(DiaryObservationInput.start))!
          .compareTo(DiaryUtcInstant.tryParse(draft.rows[0].value(DiaryObservationInput.end))!),
      lessThan(0),
    );
    expect(
      previewDiary(d, a, draft.choose(DiaryObstructionChoice.unspecified)),
      DiaryPreviewStatus.incomplete,
    );
    final none = draft.choose(DiaryObstructionChoice.none);
    expect(none.rows, isEmpty);
    expect(previewDiary(d, a, none), DiaryPreviewStatus.provisional);
    expect(previewDiary(d, a, none.choose(DiaryObstructionChoice.observations)),
        DiaryPreviewStatus.incomplete);
    expect(draft.rows, hasLength(2));
    final changed = draft.edit(0, DiaryObservationInput.impact, 'Andere Auswirkung');
    expect(draft.rows[0].value(DiaryObservationInput.impact), 'Montagebeginn verzögert');
    expect(changed.rows[1], same(draft.rows[1]));
  });

  test('half-open exact day bounds, adjacent and overlapping allowed, no cross-day rounding', () {
    final d = definition();
    final a = basis(d);
    final draft = heating(d, a);
    final firstTick = observation(
      draft, 0,
      d.window.start.wire, '2026-12-23T23:00:00.0000001Z',
      'A', 'B',
    );
    final lastTick = observation(
      firstTick, 1,
      '2026-12-24T22:59:59.9999999Z', d.window.end.wire,
      'C', 'D',
    );
    expect(previewDiary(d, a, lastTick), DiaryPreviewStatus.provisional);
    final adjacent = observation(
      firstTick, 1,
      '2026-12-23T23:00:00.0000001Z', '2026-12-23T23:00:00.0000002Z',
      'C', 'D',
    );
    expect(previewDiary(d, a, adjacent), DiaryPreviewStatus.provisional);
    for (final invalid in [
      firstTick.edit(0, DiaryObservationInput.start, '2026-12-23T22:59:59.9999999Z'),
      firstTick.edit(0, DiaryObservationInput.end, d.window.start.wire),
      firstTick.edit(0, DiaryObservationInput.end, '2026-12-23T22:59:59.9999999Z'),
      lastTick.edit(1, DiaryObservationInput.end, '2026-12-24T23:00:00.0000001Z'),
      lastTick.edit(1, DiaryObservationInput.start, d.window.end.wire),
      firstTick.edit(0, DiaryObservationInput.end, '2026-12-23T23:00:00.0000001'),
    ]) {
      expect(previewDiary(d, a, invalid), DiaryPreviewStatus.invalid);
    }
    expect(previewDiary(d, a, firstTick.edit(0, DiaryObservationInput.end, '')),
        DiaryPreviewStatus.incomplete);
    expect(previewDiary(d, a, firstTick.edit(0, DiaryObservationInput.cause, '')),
        DiaryPreviewStatus.incomplete);
  });

  test('UTF8 byte limits, no silent truncation, explicit invalid and incomplete choices', () {
    final d = definition();
    final a = basis(d);
    final ready = heating(d, a);
    var exact = ready.editSummary('ä' * 2048)
        .edit(0, DiaryObservationInput.cause, 'ä' * 256)
        .edit(0, DiaryObservationInput.impact, 'ä' * 512);
    expect(previewDiary(d, a, exact), DiaryPreviewStatus.provisional);
    for (final bad in [
      exact.editSummary('ä' * 2049),
      exact.edit(0, DiaryObservationInput.cause, 'ä' * 257),
      exact.edit(0, DiaryObservationInput.impact, 'ä' * 513),
      exact.edit(0, DiaryObservationInput.cause, 'a\u0000'),
      exact.edit(0, DiaryObservationInput.impact, ' '),
      exact.editSummary(String.fromCharCode(0xd800)),
    ]) {
      expect(previewDiary(d, a, bad), DiaryPreviewStatus.invalid);
    }
    final rejected = ready.editSummary('x' * 4097);
    expect(rejected.summary, ready.summary);
    expect(rejected.rejectedSummary, isTrue);
    expect(previewDiary(d, a, rejected), DiaryPreviewStatus.invalid);
    expect(previewDiary(d, a, rejected.editSummary('neu')), DiaryPreviewStatus.provisional);
    exact = ready.edit(0, DiaryObservationInput.cause, 'x' * 513);
    expect(exact.rows[0].value(DiaryObservationInput.cause),
        ready.rows[0].value(DiaryObservationInput.cause));
    expect(previewDiary(d, a, exact), DiaryPreviewStatus.invalid);
    expect(previewDiary(d, a, exact.edit(0, DiaryObservationInput.cause, 'neu')),
        DiaryPreviewStatus.provisional);
    expect(previewDiary(d, a, ready.editSummary('')), DiaryPreviewStatus.incomplete);
  });

  test('bounded immutable rows; removed local keys cannot alias a newly added observation', () {
    final d = definition();
    final a = basis(d);
    var draft = DiaryPreviewDraft.start(d, a)
        .choose(DiaryObstructionChoice.observations);
    for (var i = 0; i < diaryObservationLimit; i++) {
      draft = draft.add();
    }
    expect(draft.rows, hasLength(64));
    expect(draft.canAdd, isFalse);
    expect(draft.add(), same(draft));
    final first = draft.rows.first.rowKey;
    final next = draft.remove(first).add();
    expect(next.rows, hasLength(64));
    expect(next.rows.last.rowKey, 64);
    expect(next.edit(first, DiaryObservationInput.cause, 'alte Eingabe'), same(next));
    expect(next.rows.last.value(DiaryObservationInput.cause), isEmpty);
    final modeChanged = next.choose(DiaryObstructionChoice.none)
        .choose(DiaryObstructionChoice.observations).add();
    expect(modeChanged.rows.single.rowKey, 65);
    expect(modeChanged.edit(64, DiaryObservationInput.impact, 'alt'), same(modeChanged));
    expect(() => next.rows.clear(), throwsUnsupportedError);
    expect(() => next.rows.last.values.clear(), throwsUnsupportedError);
    expect(() => next.rows.last.rejected.clear(), throwsUnsupportedError);
  });

  test('only exact current synthetic definition and basis; no old draft transplant', () {
    final d = definition();
    final a = basis(d);
    final draft = heating(d, a);
    expect(previewDiary(d, a, draft), DiaryPreviewStatus.provisional);
    expect(previewDiary(d, basis(d), draft), DiaryPreviewStatus.blocked);
    expect(previewDiary(d, basis(d), null), DiaryPreviewStatus.incomplete);
    for (final denied in [
      null,
      basis(d, synthetic: false),
      basis(d, forDefinition: definition()),
      basis(d, owner: assignment(tenant: 90)),
      basis(d, owner: assignment(company: 90)),
      basis(d, owner: assignment(branch: 90)),
      basis(d, owner: assignment(user: 90)),
      basis(d, owner: assignment(membership: 90)),
      basis(d, owner: assignment(customer: 90)),
      basis(d, owner: assignment(project: 90)),
      basis(d, owner: assignment(plan: 90)),
      basis(d, owner: assignment(task: 90)),
      basis(d, owner: assignment(package: 90)),
      basis(d, owner: assignment(order: 90)),
      basis(d, owner: assignment(site: 90)),
      basis(d, owner: assignment(employee: 90)),
      basis(d, owner: assignment(employeeRevision: 90)),
      basis(d, owner: assignment(appointment: 90)),
      basis(d, owner: assignment(assignmentId: 90)),
      basis(d, owner: assignment(assignmentRevision: 90)),
      basis(d, owner: assignment(allocationRevision: 90)),
      basis(d, owner: assignment(team: 90)),
      basis(d, expected: head(diary: 90)),
      basis(d, expected: head(revision: 1)),
      basis(d, window: day(date: '2026-12-25',
          start: '2026-12-24T23:00:00.0000000Z',
          end: '2026-12-25T23:00:00.0000000Z')),
    ]) {
      expect(previewDiary(d, denied, draft), DiaryPreviewStatus.blocked);
      if (denied != null) {
        expect(() => DiaryPreviewDraft.start(d, denied), throwsArgumentError);
      }
    }
    final fresh = definition();
    expect(previewDiary(fresh, basis(fresh), draft), DiaryPreviewStatus.blocked);
    final correction = definition(expected: head(revision: 1));
    expect(previewDiary(correction, basis(correction), draft), DiaryPreviewStatus.blocked);
    expect(previewDiary(correction, basis(correction), null), DiaryPreviewStatus.incomplete);
    expect(previewDiary(correction, basis(correction, expected: DiaryHead(
        id: correction.head.id, expectedRevision: 1, previousDigest: 'b' * 64)), null),
        DiaryPreviewStatus.blocked);
  });

  test('malformed head or assignment cannot define a synthetic preview', () {
    for (final invalid in [
      DiaryHead(id: id(0), expectedRevision: 0, previousDigest: null),
      DiaryHead(id: id(16), expectedRevision: -1, previousDigest: null),
      DiaryHead(id: id(16), expectedRevision: 0, previousDigest: 'a' * 64),
      DiaryHead(id: id(16), expectedRevision: 1, previousDigest: null),
      DiaryHead(id: id(16), expectedRevision: 1, previousDigest: 'A' * 64),
      DiaryHead(id: id(16), expectedRevision: 1, previousDigest: 'a' * 63),
      DiaryHead(id: id(16), expectedRevision: 9007199254740992, previousDigest: 'a' * 64),
    ]) {
      expect(() => definition(expected: invalid), throwsArgumentError);
    }
    for (final invalid in [
      assignment(branch: 0),
      assignment(user: 0),
      assignment(plan: 0),
      assignment(employeeRevision: 0),
      assignment(allocationRevision: 0),
      assignment(assignmentRevision: 9007199254740992),
      assignment(team: 0),
    ]) {
      expect(() => definition(owner: invalid), throwsArgumentError);
    }
  });
}
