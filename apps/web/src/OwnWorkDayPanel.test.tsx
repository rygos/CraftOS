import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { OwnWorkDayPanel, WorkDayResult, type WorkDay } from './OwnWorkDayPanel';

const sample: WorkDay = {
  day: '2027-01-04', start: '2027-01-03T23:00:00Z', end: '2027-01-04T23:00:00Z',
  evaluatedAt: '2027-01-05T09:00:00Z', status: 'Available',
  model: { name: 'Testwoche', modelRevision: 1, assignmentRevision: 2, creditWork: true,
    creditTravel: false, creditBreak: true, maximumShiftMinutes: 110, minimumRestMinutes: 600 },
  totalsTicks: { work: '54000000000', travel: '18000000000', break: '9000000000' }, gapsTicks: '27000000000',
  targetTicks: '66000000000', creditedTicks: '63000000000', differenceTicks: '-3000000000',
  overtimeTicks: '0', shifts: [{ sheetId: 'eins', version: 1, start: '2027-01-04T08:00:00Z',
    end: '2027-01-04T11:00:00Z', restTicks: null, rulesClear: true, warnings: [] }],
};

test('displays scored kinds, effective revision, signed difference and a genuine zero', () => {
  const view = renderToStaticMarkup(<WorkDayResult result={sample} />);
  expect(view).toContain('Für Ist und Höchstzeit zählen Arbeit, Pause');
  expect(view).toContain('Korrektur 1');
  expect(view).toContain('−5 Min.');
  expect(view).toContain('Überstunden</dt><dd>0 Min.');
  expect(view).toContain('Ruhezeit ungeprüft');
  const negative = renderToStaticMarkup(<WorkDayResult result={{ ...sample, differenceTicks: '-1' }} />);
  expect(negative).toContain('−0,0000001 Sek.');
  const positive = renderToStaticMarkup(<WorkDayResult result={{ ...sample, differenceTicks: '6000000000' }} />);
  expect(positive).toContain('+10 Min.');
});

test('an unknown model or incomplete shift rules cannot turn into a zero balance or an all clear', () => {
  const view = renderToStaticMarkup(<WorkDayResult result={{ ...sample, status: 'MissingModel', model: null,
    targetTicks: null, creditedTicks: null, differenceTicks: null, overtimeTicks: null,
    shifts: [{ ...sample.shifts[0], rulesClear: false }] }} />);
  expect(view).toContain('kein Arbeitszeitmodell');
  expect(view).toContain('Schichtprüfung offen');
  expect(view).toContain('Überstunden</dt><dd>Offen');
  expect(view).not.toContain('Keine Warnung');
});

test('the self-service day form requests only a Berlin date', () => {
  const form = renderToStaticMarkup(<OwnWorkDayPanel busy={false} clear={() => {}} run={async () => {}}
    api={async () => { throw Error(); }} back={() => {}} company={{ id: 'betrieb', name: 'Testwerk' }} />);
  expect(form).toContain('Kalendertag in Berlin');
  expect(form).toMatch(/<button[^>]+type="submit"[^>]*>Tag auswerten<\/button>/);
  expect(form).not.toMatch(/Mitarbeiter|Mitgliedschaft|Personalnummer/);
});
