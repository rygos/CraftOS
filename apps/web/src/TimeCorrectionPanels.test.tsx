import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { CorrectionPanel, ReviewPanel } from './TimeCorrectionPanels';
import { correctionInput, type CorrectionHistory, type Proposal } from './timeCorrections';
import type { Sheet } from './ownTimes';

const company = { id: 'firma', name: 'Prüfwerk' };
const controls = { company, back: () => {}, busy: false, clear: () => {}, run: async () => {},
  api: async () => { throw Error('Keine automatische Anfrage'); } };
const start = '2027-10-31T00:00:00Z';
const end = '2027-10-31T02:00:00Z';
const original: Sheet = { id: 'sheet', start, end, intervals: [{ kind: 'Work', start, end }],
  totalsTicks: { work: '72000000000', travel: '0', break: '0' } };
const history: CorrectionHistory = { canRequest: true, original, effective: original, version: 0,
  workStart: start, workEnd: end, items: [] };
const request: Proposal = { id: 'request', baseVersion: 0, start, previousEnd: end,
  proposedEnd: '2027-10-31T01:30:00Z', reason: 'Ende korrigiert', requestedAt: end };

test('the end retains all seven digits and the explicit choice in the repeated hour', () => {
  const point = { day: '2027-10-31', clock: '02:30:00,0000001' };
  expect(correctionInput(history, point, 'Test')).toMatch(/UTC-Versatz/);
  const later = { ...point, offset: '+01:00' };
  const first = correctionInput(history, later, '  Test ');
  if (typeof first === 'string') throw Error(first);
  expect(first).toEqual({ requestId: expect.any(String), baseVersion: 0,
    reason: 'Test', end: '2027-10-31T02:30:00.0000001+01:00' });
  expect(correctionInput(history, later, 'Test', first)).toBe(first);
  expect(correctionInput(history, later, 'Neu', first)).not.toBe(first);
  expect(correctionInput({ ...history, version: 1 }, later, 'Test', first)).not.toBe(first);
  expect(correctionInput(history, { ...point, offset: '+02:00' }, 'Test', first)).not.toBe(first);
});

test('a reason, a changed end after the start and an existing Berlin time are required', () => {
  const point = { day: '2027-10-31', clock: '02:30', offset: '+01:00' };
  for (const reason of ['', '  ', 'x'.repeat(241), 'x\ny'])
    expect(correctionInput(history, point, reason)).toMatch(/Begründung/);
  expect(correctionInput(history, { ...point, day: '2027-03-28' }, 'Test')).toMatch(/gibt es in Berlin nicht/);
  expect(correctionInput(history, { ...point, clock: '03:00' }, 'Test')).toMatch(/geändertes/);
  expect(correctionInput(history, { ...point, clock: '01:59' }, 'Test')).toMatch(/nach dem Beginn/);
  expect(correctionInput({ ...history, canRequest: false }, point, 'Test')).toMatch(/neu laden/);
});

test('an open proposal blocks a second request and readers cannot decide', () => {
  const pending = { ...history, canRequest: false, items: [{ request, decision: null, withdrawnAt: null, canWithdraw: false }] };
  const page = renderToStaticMarkup(<CorrectionPanel {...controls} first={pending} />);
  expect(page).toContain('Ein Antrag ist noch offen.');
  expect(page).not.toContain('Korrektur beantragen');
  expect(page).not.toContain('Rücknahme bestätigen');
  const queue = { items: [request], canDecide: false, next: null };
  const list = renderToStaticMarkup(<ReviewPanel {...controls} first={queue} />);
  expect(list).toContain('Ende korrigiert');
  expect(list).not.toContain('Entscheidung speichern');
  expect(list).not.toContain('Genehmigen');
  expect(list).not.toContain('Rücknahme bestätigen');
  expect(renderToStaticMarkup(<ReviewPanel {...controls} first={{ ...queue, canDecide: true }} />))
    .toContain('Entscheidung speichern');
});

test('only the open own request offers withdrawal and a withdrawn one has no decision', () => {
  const open = { request, decision: null, withdrawnAt: null, canWithdraw: true };
  const pending = renderToStaticMarkup(<CorrectionPanel {...controls}
    first={{ ...history, canRequest: false, items: [open] }} />);
  expect(pending).toContain('Korrekturantrag zurücknehmen');
  expect(pending).toContain('Rücknahme bestätigen');
  const closed = { ...open, canWithdraw: false, withdrawnAt: '2027-11-01T10:00:00Z' };
  const page = renderToStaticMarkup(<CorrectionPanel {...controls} first={{ ...history, items: [closed] }} />);
  expect(page).toContain('Zurückgenommen');
  expect(page).toContain('Korrektur beantragen');
  for (const text of ['Genehmigt', 'Abgelehnt', 'Rücknahme bestätigen', 'Ein Antrag ist noch offen.'])
    expect(page).not.toContain(text);
});
