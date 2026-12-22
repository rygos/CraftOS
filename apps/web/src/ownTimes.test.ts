import { expect, test } from 'vitest';
import { berlinChoices, berlinLabel, durationLabel, ownTimesPath, recording, timeDraft,
  type LocalInterval, type LocalPoint } from './ownTimes';

const at = (clock: string, day = '2027-04-01', offset?: string): LocalPoint => ({ day, clock, offset });
const work: LocalInterval = { kind: 'Work', start: at('07:30'), end: at('08:00') };
const drive: LocalInterval = { kind: 'Travel', start: at('08:00'), end: at('08:30') };
const pause: LocalInterval = { kind: 'Break', start: at('08:45'), end: at('09:00') };

test('the company-scoped request includes all activities in entered order and keeps gaps', () => {
  expect(ownTimesPath('werk')).toBe('/time-tracking/companies/werk/me/timesheets');
  const draft = timeDraft([drive, pause, work]);
  if (typeof draft === 'string') throw Error(draft);
  expect(draft.start).toBe('2027-04-01T07:30:00+02:00');
  expect(draft.end).toBe('2027-04-01T09:00:00+02:00');
  expect(draft.intervals.map(i => i.kind)).toEqual(['Travel', 'Break', 'Work']);
  const input = recording(draft);
  expect(Object.keys(input).sort()).toEqual(['end', 'intervals', 'requestId', 'start']);
  expect(recording(structuredClone(draft), input).requestId).toBe(input.requestId);
  expect(recording({ ...draft, end: '2027-04-01T09:15:00+02:00' }, input).requestId).not.toBe(input.requestId);
  expect(recording({ ...draft, intervals: draft.intervals.toReversed() }, input).requestId).not.toBe(input.requestId);
});

test('missing spring hour is rejected and the valid span lasts an hour', () => {
  const point = (clock: string) => at(clock, '2027-03-28');
  expect(berlinChoices(point('02:30'))).toEqual([]);
  expect(timeDraft([{ ...work, start: point('02:30') }])).toMatch(/gibt es in Berlin nicht/);
  const start = berlinChoices(point('01:30'))![0];
  const end = berlinChoices(point('03:30'))![0];
  expect(end.ticks - start.ticks).toBe(36000000000n);
});

test('autumn requires a choice between the two occurrences and displays the actual offset', () => {
  const point = at('02:30', '2026-10-25');
  expect(berlinChoices(point)?.map(c => c.offset)).toEqual(['+02:00', '+01:00']);
  expect(timeDraft([{ ...work, start: point, end: point }])).toMatch(/UTC-Versatz/);
  const day = timeDraft([{ ...work, start: { ...point, offset: '+02:00' }, end: { ...point, offset: '+01:00' } }]);
  expect(day).toMatchObject({ start: '2026-10-25T02:30:00+02:00', end: '2026-10-25T02:30:00+01:00' });
  expect(berlinLabel('2026-10-25T00:30:00Z')).toContain('02:30 UTC+02:00');
  expect(berlinLabel('2026-10-25T01:30:00Z')).toContain('02:30 UTC+01:00');
});

test('midnight and 100 ns survive input, overlap decisions, durations and display', () => {
  const start = at('23:59:59,9999999');
  const end = at('00:00', '2027-04-02');
  expect(timeDraft([{ ...drive, start, end }])).toMatchObject({
    start: '2027-04-01T23:59:59.9999999+02:00', end: '2027-04-02T00:00:00+02:00'
  });
  expect(durationLabel('1')).toBe('0,0000001 Sek.');
  expect(durationLabel('0')).toBe('0 Min.');
  expect(durationLabel('36000000000')).toBe('1 Std.');
  expect(durationLabel('3155378975999999999')).toBe('87649415 Std. 59 Min. 59,9999999 Sek.');
  expect(berlinLabel('2027-04-01T22:00:00.0000001Z')).toContain('00:00:00,0000001 UTC+02:00');
  expect(timeDraft([work, { ...drive, start: at('07:59:59.9999999') }])).toMatch(/überschneiden/);
});

test('invalid or incomplete rows are not normalized into a different recording', () => {
  expect(timeDraft([])).toMatch(/Abschnitt/);
  expect(timeDraft([{ ...work, end: work.start }])).toMatch(/nach dem Beginn/);
  expect(timeDraft([{ ...work, end: at('01:00') }])).toMatch(/Folgetag/);
  for (const start of [at(''), at('07:30:00.12345678'), at('24:00'), at('07:30', '2027-02-29')])
    expect(timeDraft([{ ...work, start }])).toMatch(/Datum und Uhrzeit/);
});
