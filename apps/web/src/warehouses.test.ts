import { expect, test } from 'vitest';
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
  unit: 'STK', sequence: 3, onHand: '2', reserved: '0', available: '2' };
const item: StoredArticle = { stock, hazard: null, quantities: [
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
