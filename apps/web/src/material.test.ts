import { expect, test } from 'vitest';
import { combineJournal, destinations, emptyFilters, journalUrl, labelCaption, markings,
  orderRef, selectedSite, usable, type Destination, type Journal, type LabelStock } from './material';
import type { Place } from './warehouses';

const tag = { serial: 'S-2', batch: 'B-10' };
const place: Place = { id: 'B', code: '02', name: 'Fach', location: 'H', locationName: 'Halle', initial: false,
  permit: { revision: 1, allowed: true, reason: 'Prüfung', recordedAt: '2026-01-02T10:00:00Z' } };
const site: Destination = { accountId: 'lager', warehouse: 'L', name: 'Werk', sequence: 12,
  places: [{ ...place, id: 'A', permit: null, initial: true }, place] };

test('offers matching free labels at a single bin and keeps supplier stock separate', () => {
  const part: LabelStock = { ...tag, placeId: 'B', quantity: '1', free: '1', supplierId: null };
  const labels = [part, { ...part, supplierId: 'S' }, { ...part, placeId: 'A' }, { ...part, free: '0' }];
  expect(usable(labels, 'B', null)).toEqual([part]);
  expect(usable(labels, 'B', 'S')).toEqual([labels[1]]);
  expect(markings({ batch: null, serial: null })).toBe('');
  expect(labelCaption(part, 'STK')).toBe('Serie S-2 · Charge B-10 · 1 STK frei');
});

test('excludes the source and honors both approvals before constructing a target', () => {
  const hazard = { revision: 1, approved: true, reason: 'Test', name: 'Prüfstoff', number: 'G',
    reference: 'Blatt', information: 'Information', recordedAt: '2026-01-02T10:00:00Z' };
  const options = destinations([site], hazard, 'A');
  expect(options[0].places).toEqual([place]);
  expect(selectedSite(options, 'B')).toEqual({ accountId: 'lager', placeId: 'B', sequence: 12 });
  expect(selectedSite(options, 'A')).toBeUndefined();
  expect(destinations([site], hazard, 'B')).toEqual([]);
  expect(destinations([site], { ...hazard, approved: false })).toEqual([]);
  expect(destinations([site], null, 'B')[0].places[0].id).toBe('A');
});

test('encodes trace filters and issues customer and order identifiers together', () => {
  expect(orderRef('customer/order')).toEqual({ customerId: 'customer', orderId: 'order' });
  expect(orderRef('')).toBeUndefined();
  expect(journalUrl('/card', emptyFilters)).toBe('/card/journal');
  expect(journalUrl('/card', { order: ' AU-15 ', serial: 'A&B', batch: ' ' }, 'id'))
    .toBe('/card/journal?serial=A%26B&order=AU-15&before=id');
});

test('refuses to combine pages after a change in stock or order access', () => {
  const journal: Journal = { next: 'more', items: [], tracking: null, destinations: [site], labels: [],
    canChangeTracking: false, rights: { orders: true, correct: false, value: false, editPrice: false, reserve: false } };
  expect(combineJournal(journal, { ...journal, next: null }).next).toBeNull();
  expect(() => combineJournal(journal, { ...journal, destinations: [{ ...site, sequence: 13 }] })).toThrow();
  expect(() => combineJournal(journal, { ...journal, rights: { ...journal.rights, orders: false } })).toThrow();
});
