import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { OwnPeriodResult, OwnPeriodPanel, PeriodReviewPanel } from './TimePeriodPanels';
import { lastClosedMonth, periodPath, withdrawalPath, type OwnPeriod, type SubmittedPeriod } from './timePeriods';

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
  const html = renderToStaticMarkup(<OwnPeriodPanel {...controls} />);
  expect(html).toContain('Hilfe: Monatsstand laden');
  expect(html).toContain('tatsächlich erfassten Zeiten');
  expect(html).toContain('Wochenmodell');
  expect(html).not.toContain('Monat einreichen');
});

test('a readable snapshot displays offsets and exact durations with no decision for a reader', () => {
  const first = { items: [item], next: null, canDecide: false };
  const html = renderToStaticMarkup(<PeriodReviewPanel {...controls} first={first} />);
  expect(html).toContain('Vorherige Freigabe');
  expect(html).toContain('freigabe-id');
  expect(html).toContain('1 Std. 0,0000001 Sek.');
  expect(html).toContain('02:30 UTC+02:00');
  expect(html).toContain('02:30:00,0000001 UTC+01:00');
  expect(html).toContain('Hilfe: Offene Monatsanträge');
  expect(html).not.toContain('Hilfe: Entscheidung');
  expect(html).not.toContain('Entscheidung speichern');
  expect(html).not.toContain('Monatsantrag zurücknehmen');
});

test('a reviewed zero successor explains why its previous approval is still referenced', () => {
  const report = { totalsTicks: { work: '0', travel: '0', break: '0', gaps: '0' }, intervals: [] };
  const first = { items: [{ ...item, report }], canDecide: true, next: null };
  const html = renderToStaticMarkup(<PeriodReviewPanel {...controls} first={first} />);
  expect(html).toContain('In diesem Folgestand entfallen alle Zeitabschnitte.');
  expect(html).toContain('freigabe-id');
  expect(html).toContain('Genehmigen');
});

test('outdated submissions allow only rejection and pagination stays available', () => {
  const render = (stale: boolean) => renderToStaticMarkup(<PeriodReviewPanel {...controls}
    first={{ items: [{ ...item, stale }], canDecide: true, next: 'weiter' }} />);
  expect(render(false)).toContain('Hilfe: Entscheidung für Monat 10.2027');
  expect(render(false)).toContain('Genehmigen');
  const stale = render(true);
  expect(stale).not.toContain('Hilfe: Entscheidung');
  expect(stale).not.toContain('Genehmigen');
  expect(stale).toContain('Ablehnen');
  expect(stale).toContain('Stand überholt');
  expect(stale).toContain('Weitere Anträge');
});

const stampCheck = 'Wählen Sie dann erneut „Monatsstand laden“ und prüfen Sie die Zeiten.';

function loadedMonth(page: OwnPeriod) {
  const noAction = () => { throw Error('Keine automatische Monatsaktion'); };
  return renderToStaticMarkup(<OwnPeriodResult page={page} busy={false} submit={noAction} withdraw={noAction} />);
}

test('an unresolved stamp has no zero totals or correction prompt when no shift is recorded', () => {
  const empty = { totalsTicks: { work: '0', travel: '0', break: '0', gaps: '0' }, intervals: [] };
  const page: OwnPeriod = { month: item.month, current: empty, blocked: 'Stamp', preview: null, items: [] };
  const html = loadedMonth(page);
  expect(html).toContain('Ungeklärte Stempelung · 10.2027');
  expect(html).toContain('Das Laden bestätigt die Stempelung nicht.');
  expect(html).toContain(stampCheck);
  expect(html).toContain('Eine Monatsfreigabe ist erst nach der Klärung möglich.');
  expect(html).not.toContain('own-time-totals');
  expect(html).not.toContain('0 Min.');
  const stale = loadedMonth({ ...page, preview: 'alter-stand' });
  expect(stale).not.toContain('leeren Folgestand');
  expect(stale).not.toContain('Monat einreichen');
  const cleared = loadedMonth({ ...page, blocked: null, preview: 'neu' });
  expect(cleared).toContain('leeren Folgestand');
  expect(cleared).toContain('Hilfe: Monat einreichen');
  expect(cleared).toContain('offenen Antrag');
  expect(cleared).toContain('>Monat einreichen</button>');
});

test('existing work stays visible as a partial total until all stamps are resolved', () => {
  const page: OwnPeriod = { month: item.month, current: item.report, blocked: 'Stamp', preview: null, items: [] };
  const html = loadedMonth(page);
  expect(html).toContain(stampCheck);
  expect(html).toContain('Bisher erfasste Zeiten');
  expect(html).toContain('Die ungeklärte Stempelung ist in diesen Summen noch nicht enthalten.');
  expect(html).toContain('1 Std. 0,0000001 Sek.');
  expect(html).toContain('02:30:00,0000001 UTC+01:00');
  const cleared = loadedMonth({ ...page, blocked: null, preview: 'neu' });
  expect(cleared).toContain('Aktueller Stand · 10.2027');
  expect(cleared).not.toContain('Ungeklärte Stempelung');
  expect(cleared).not.toContain(stampCheck);
  expect(loadedMonth({ ...page, blocked: 'Correction' })).not.toContain(stampCheck);
  expect(cleared).toContain('1 Std. 0,0000001 Sek.');
});

test('a prior decision stays visible and withdrawal does not promise immediate resubmission', () => {
  const open = { submission: { ...item, stale: true }, decision: null, withdrawnAt: null, canWithdraw: true };
  const earlier = {
    submission: { ...item, id: 'freigabe-id', version: 1, previousId: null },
    decision: { approved: true, decidedAt: '2027-11-01T11:00:00Z' }, withdrawnAt: null, canWithdraw: false
  };
  const page: OwnPeriod = { month: item.month, current: item.report, blocked: 'Stamp', preview: null,
    items: [open, earlier] };
  const html = loadedMonth(page);
  expect(html).toContain('Version 1 · Genehmigt');
  expect(html).toContain('Version 2 · Offen');
  expect(html).toContain('Stand überholt.');
  expect(html.match(/Rücknahme bestätigen/g)).toHaveLength(1);
  expect(html).toContain('Vor einer erneuten Einreichung muss die Stempelung geklärt sein.');
  expect(html).not.toContain('Monat einreichen');
  const withdrawn = loadedMonth({ ...page, items: [
    { ...open, submission: item, withdrawnAt: '2027-11-03T11:00:00Z', canWithdraw: false }, earlier
  ] });
  expect(withdrawn).toContain('Version 2 · Zurückgenommen');
  expect(withdrawn).toContain('Version 1 · Genehmigt');
  expect(withdrawn).not.toContain('Rücknahme bestätigen');
  expect(withdrawn).not.toContain('Monat einreichen');
  expect(loadedMonth({ ...page, blocked: 'Pending' })).toContain('in Ihrer aktuellen Niederlassung erneut einreichen');
});
