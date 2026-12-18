import { expect, test } from 'vitest';
import type { Journal } from './material';
import { allowedRefill, prepareRefill } from './refills';
import { eligiblePlaces, findWarehouses, suppliersAt, type Place, type StoredArticle, type WarehouseRow } from './warehouses';

const branch = { id: 'HH', code: 'HH', name: 'Hamburg' };
const main: WarehouseRow = { id: 'A', code: 'A1', name: 'Magazin', kind: 'main', branch,
  assignment: null, writable: true, places: 2, accounts: 4, locations: 1 };

test('combines tokens for site type and assignment without widening the branch', () => {
  const car: WarehouseRow = { ...main, id: 'V', kind: 'vehicle', name: 'Kundendienst', assignment: 'HH-AB 204' };
  const south = { ...car, id: 'B', branch: { id: 'HL', code: 'HL', name: 'Lübeck' } };
  expect(findWarehouses([main, car, south], ' Fahrzeug  204 ', 'HL')).toEqual([south]);
  expect(findWarehouses([main, car, south], 'hamburg KUNDEN', '')).toEqual([car]);
  expect(findWarehouses([main, car], 'werkstatt', '')).toEqual([]);
});

const decision = { revision: 1, reason: 'Prüfung', recordedAt: '2026-01-02T10:00:00Z' };
const shelf: Place = { id: '1', code: 'L1', name: 'Fach', location: 'H', locationName: 'Halle', initial: true, permit: null };
const safe = { ...shelf, id: '2', initial: false, permit: { ...decision, allowed: true } };
const places = [shelf, safe];
const stock = { id: 'R', warehouse: 'HH-01', article: { productId: 'P', variantId: 'V', number: 'R', name: 'Ring', variant: 'S' },
  unit: 'STK', sequence: 3, onHand: '2', reserved: '0', available: '2',
  limits: { target: '12', enabled: true, revision: 3 } };
const item: StoredArticle = { stock, hazard: null, refill: null, quantities: [
  { placeId: shelf.id, own: '2', consignments: [] },
  { placeId: safe.id, own: '0', consignments: [{ supplierId: '42', number: 'GH', name: 'Werk', quantity: '3' }] }
] };

test('own stock, consignment and returns select their actual place and owner', () => {
  expect(eligiblePlaces(item, places, 'in')).toEqual(places);
  expect(eligiblePlaces(item, places, 'out')).toEqual([shelf]);
  expect(eligiblePlaces(item, places, 'take')).toEqual([safe]);
  expect(suppliersAt(item, shelf.id)).toEqual([]);
  expect(suppliersAt(item, safe.id)).toEqual([{ id: '42', number: 'GH', name: 'Werk' }]);
});

test('both releases are needed for a hazardous receipt, issue remains possible', () => {
  const hazard = { ...decision, number: 'X', name: 'Probe', reference: 'V1', information: 'Test', approved: false };
  const sample = { ...item, hazard };
  expect(eligiblePlaces(sample, places, 'consign')).toEqual([]);
  expect(eligiblePlaces(sample, places, 'take')).toEqual([]);
  expect(eligiblePlaces(sample, places, 'return')).toEqual([safe]);
  expect(eligiblePlaces(sample, places, 'out')).toEqual([shelf]);
  expect(eligiblePlaces({ ...item, hazard: { ...hazard, approved: true } }, places, 'in')).toEqual([safe]);
});

const depot = { accountId: 'DEPOT', warehouse: 'L1', name: 'Lager', sequence: 2, places };
const van = { ...depot, accountId: stock.id, warehouse: stock.warehouse, sequence: stock.sequence };
const source = { accountId: depot.accountId, warehouse: depot.warehouse, name: depot.name, sequence: depot.sequence,
  revision: 1, supply: '13', quantity: '10' };
const missing: StoredArticle = { ...item, refill: { missing: '10', status: 'ready', source } };
const label = { serial: null, batch: 'CH-03', supplierId: null, placeId: shelf.id, quantity: '90', free: '3.625' };
const journal: Journal = {
  next: null, items: [], tracking: null, canChangeTracking: false, destinations: [depot, van],
  rights: { orders: false, correct: false, reserve: false, value: false, editPrice: false },
  labels: [label, { ...label, free: '0' }, { ...label, supplierId: '42', free: '25' },
    { ...label, placeId: safe.id, free: '12' }]
};

test('prepares only own free stock and limits each bin to the smaller of proposal and free quantity', () => {
  const plan = prepareRefill(missing, journal);
  expect(plan.options.map(entry => [entry.row.placeId, entry.maximum])).toEqual([['2', '10'], ['1', '3.625']]);
  expect(plan.options[1].row.batch).toBe('CH-03');
  expect(allowedRefill('3.625000', '3.625')).toBe(true);
  expect(allowedRefill('0.000001', '0.000001')).toBe(true);
  for (const bad of ['3.625001', '0', '-1', '0.0000001', '4e0', '']) expect(allowedRefill(bad, '3.625')).toBe(false);
});

test('rejects stale, missing or depleted transfer routes and excludes unapproved destination bins', () => {
  const hazard = { ...decision, number: 'X', name: 'Probe', reference: 'V1', information: 'Test', approved: true };
  expect(prepareRefill({ ...missing, hazard }, journal).targets).toEqual([safe]);
  const expectStale = (changes: Partial<Journal>) => {
    let code: unknown;
    try { prepareRefill(missing, { ...journal, ...changes }); } catch (error) { code = error; }
    expect(code).toBe(409);
  };
  expectStale({ labels: [] });
  expectStale({ destinations: [van] });
  expectStale({ destinations: [{ ...depot, sequence: 8 }, van] });
  expectStale({ destinations: [depot, { ...van, sequence: 8 }] });
});
