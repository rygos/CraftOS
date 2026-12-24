import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { OwnPeriodPanel, PeriodReviewPanel } from './TimePeriodPanels';
import { lastClosedMonth, periodPath, withdrawalPath, type SubmittedPeriod } from './timePeriods';

const controls = { company: { id: 'betrieb', name: 'Beispielwerk' }, back: () => {}, busy: false, clear: () => {},
  run: async () => {}, api: async () => { throw Error('Keine automatische Anfrage'); } };
const item: SubmittedPeriod = {
  id: 'monat-id', month: '2027-10', version: 2, previousId: 'freigabe-id', stale: false,
  submittedAt: '2027-11-02T10:00:00Z', report: {
    totalsTicks: { work: '36000000001', travel: '0', break: '0', gaps: '0' },
    intervals: [{ kind: 'Work', start: '2027-10-31T00:30:00Z', end: '2027-10-31T01:30:00.0000001Z' }]
  }
};

test('only the last completed Berlin month is suggested across a year and both DST boundaries', () => {
  expect(lastClosedMonth(new Date('2026-12-31T22:59:59Z'))).toBe('2026-11');
  expect(lastClosedMonth(new Date('2026-12-31T23:00:00Z'))).toBe('2026-12');
  expect(lastClosedMonth(new Date('2027-03-31T22:00:00Z'))).toBe('2027-03');
  expect(lastClosedMonth(new Date('2027-10-31T22:59:59Z'))).toBe('2027-09');
  expect(lastClosedMonth(new Date('2027-10-31T23:00:00Z'))).toBe('2027-10');
  expect(periodPath('betrieb', '2027-10')).toBe('/time-tracking/companies/betrieb/me/periods/2027-10');
  expect(periodPath('betrieb')).toBe('/time-tracking/companies/betrieb/periods');
  expect(withdrawalPath('betrieb', 'antrag')).toBe('/time-tracking/companies/betrieb/me/periods/antrag/withdraw');
  const own = renderToStaticMarkup(<OwnPeriodPanel {...controls} />);
  expect(own).not.toContain('Monat einreichen');
  expect(own).toContain('Hilfe: Monatsstand und Einreichung');
});

test('a readable snapshot displays offsets and exact durations with no decision for a reader', () => {
  const first = { items: [item], next: null, canDecide: false };
  const html = renderToStaticMarkup(<PeriodReviewPanel {...controls} first={first} />);
  expect(html).toContain('Vorherige Freigabe');
  expect(html).toContain('freigabe-id');
  expect(html).toContain('1 Std. 0,0000001 Sek.');
  expect(html).toContain('02:30 UTC+02:00');
  expect(html).toContain('02:30:00,0000001 UTC+01:00');
  expect(html).not.toContain('Entscheidung speichern');
  expect(html).not.toContain('Hilfe: Entscheidung über Monatszeiten');
  expect(html).not.toContain('Monatsantrag zurücknehmen');
});

test('a reviewed zero successor explains why its previous approval is still referenced', () => {
  const report = { totalsTicks: { work: '0', travel: '0', break: '0', gaps: '0' }, intervals: [] };
  const first = { items: [{ ...item, report }], canDecide: true, next: null };
  const html = renderToStaticMarkup(<PeriodReviewPanel {...controls} first={first} />);
  expect(html).toContain('In diesem Folgestand entfallen alle Zeitabschnitte.');
  expect(html).toContain('freigabe-id');
  expect(html).toContain('Genehmigen');
  expect(html).toContain('Hilfe: Entscheidung über Monatszeiten');
});

test('outdated submissions allow only rejection and pagination stays available', () => {
  const render = (stale: boolean) => renderToStaticMarkup(<PeriodReviewPanel {...controls}
    first={{ items: [{ ...item, stale }], canDecide: true, next: 'weiter' }} />);
  expect(render(false)).toContain('Genehmigen');
  const stale = render(true);
  expect(stale).not.toContain('Genehmigen');
  expect(stale).toContain('Ablehnen');
  expect(stale).toContain('Stand überholt');
  expect(stale).toContain('Weitere Anträge');
});
