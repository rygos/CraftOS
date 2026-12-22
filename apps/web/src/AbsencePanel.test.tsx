import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { AbsencePanel, currentAbsences, interval, type Absence } from './AbsencePanel';
import { DutyCoverage } from './DutyCoverage';

const original: Absence = {
  id: 'A', revision: 1, revoked: false, actorMembershipId: 'M', occurredAt: '2031-02-01T08:00:00Z',
  details: { kind: 'school', from: '2031-03-30', through: '2031-03-30', allDay: true, startAt: null, endAt: null }
};

test('uses only the latest version and keeps local clock labels intact', () => {
  const corrected = { ...original, revision: 2,
    details: { ...original.details, allDay: false, startAt: '01:30', endAt: '03:30' } };
  expect(interval(original.details)).toBe('30.03.2031 · ganztägig');
  expect(interval(corrected.details)).toBe('30.03.2031 01:30 – 03:30 Uhr');
  expect(currentAbsences([corrected, original])).toEqual([corrected]);
  const other = { ...original, id: 'B' };
  expect(currentAbsences([other, { ...corrected, revoked: true, revision: 3 }, original, corrected])).toEqual([other]);
});

test('read-only HR history provides no write controls', () => {
  const employee = { id: 'P', number: '41', name: 'Test', revision: 1, job: 'Montage', branchId: null,
    teamId: null, membershipId: null, active: true, changedAt: original.occurredAt };
  const html = renderToStaticMarkup(<AbsencePanel company="Betrieb" employee={employee} history={[original]}
    editable={false} busy={false} back={() => undefined} reload={() => undefined} save={() => undefined} />);
  expect(html).toContain('Berufsschule');
  expect(html).toContain('Historie (1)');
  expect(html).not.toMatch(/Korrigieren|Widerrufen|Abwesenheit erfassen/);
});

test('uncertain coverage never appears as complete and retains independent gaps', () => {
  const html = renderToStaticMarkup(<DutyCoverage gaps={{ standby: [], uncertain: ['standby'],
    emergency: [{ startUtc: '2031-03-30T06:00:00Z', endUtc: '2031-03-30T07:00:00Z' }] }} />);
  expect(html).toContain('Besetzung ungeklärt');
  expect(html).toContain('Unbesetzt');
  expect(html).not.toContain('Lückenlos');
});
