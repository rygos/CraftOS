import { expect, test } from 'vitest';
import { changedMeasures, offerFrom, offerLimit, type GaebDraft, type GaebRow, type Schedule } from './gaeb';

const row: GaebRow = {
  id: 'A', part: '0001', index: 'B', number: '01.0001.B', depth: 1, label: 'Sitzbank',
  detail: 'Einpassen und ausrichten.\nÖlen.', quantity: '3.625', unit: 'm'
};
const schedule: Schedule = {
  name: 'LV5', title: 'Ruhebereich', version: '3.4', phase: 83, date: '2026-09-10', issued: null,
  project: { code: 'K4', title: 'Am Kai', currency: 'CHF' },
  levels: [{ type: 'BoQLevel', label: 'Los' }, { type: 'Item', label: null }, { type: 'Index', label: null }],
  lines: [{ ...row, depth: 0, number: '01', part: '01', index: null, id: 'L1', label: 'Holzbau',
    detail: null, quantity: null, unit: null }, row]
};
const draft: GaebDraft = { id: '123', revision: 3, sourceDigest: 'AB', document: schedule,
  reason: 'Aufmaß', occurredAt: '2026-09-20T08:30:00Z', actorId: '4' };

test('only edited dimensions are sent and quantities are never rounded on screen', () => {
  const change = (quantity: string, unit = 'm') =>
    changedMeasures(schedule.lines, new Map([['A', { quantity, unit }]]));
  expect(change('3,625')).toEqual([]);
  expect(change('3,000')).toEqual([{ id: 'A', quantity: '3.000', unit: 'm', valid: true }]);
  expect(change('3,625', 'm²')[0].valid).toBe(true);
  for (const bad of ['3.6251', '-1', '0', '1e5', '12.3.4', '']) expect(change(bad)[0].valid).toBe(false);
  expect(change('1', ' ')[0].valid).toBe(false);
});

test('one quote copy contains full descriptions and numbers but no invented price or duplicate group', () => {
  const copy = offerFrom(draft);
  expect(copy.currency).toBe('CHF');
  expect(copy.source).toBe('LV5 · Stand 3');
  expect(copy.edition.items).toHaveLength(1);
  expect(copy.edition.items[0]).toMatchObject({ price: '', unit: 'm', quantity: '3,625', source: 'manual',
    name: '01.0001.B · Sitzbank · Einpassen und ausrichten. Ölen.' });
  expect(offerFrom(draft).edition.items[0].id).not.toBe(copy.edition.items[0].id);
});

test('an oversized or incompatible schedule is never silently shortened for a quote', () => {
  expect(offerLimit({ ...schedule, lines: Array(60).fill(row) })).toBeNull();
  expect(offerLimit({ ...schedule, lines: Array(61).fill(row) })).toContain('60');
  expect(offerLimit({ ...schedule, lines: [{ ...row, detail: 'X'.repeat(160) }] })).toContain('01.0001.B');
  expect(offerLimit({ ...schedule, project: { code: null, title: null, currency: 'CAD' } })).toContain('Projektwährung');
});
