import { expect, test } from 'vitest';
import { localRequest, routeRequest, stopKeys } from './routePreview';

test('manual input distinguishes an empty field from zero and an explicitly unreachable direction', () => {
  const fields = new FormData();
  fields.set('AB', '');
  fields.set('BA', '0');
  expect(routeRequest(stopKeys(2), fields).legs).toEqual([
    { from: 'A', to: 'B', minutes: null }, { from: 'B', to: 'A', minutes: 0 }
  ]);
  fields.set('ABclosed', 'on');
  expect(routeRequest(stopKeys(2), fields).legs[0]).toEqual({ from: 'A', to: 'B', unreachable: true });
});

test('each distinct directed pair occurs exactly once and only the selected stops are sent', () => {
  const fields = new FormData();
  fields.set('day', '2031-04-17');
  fields.set('Astart', '08:00');
  fields.set('Aend', '08:30');
  fields.set('Aduration', '15');
  fields.set('AF', '30');
  const six = routeRequest(stopKeys(6), fields);
  expect(six.stops[0]).toEqual({ stop: 'A', earliestStart: '08:00', latestEnd: '08:30', serviceMinutes: 15 });
  expect(six.legs).toHaveLength(30);
  expect(new Set(six.legs.map(l => l.from + l.to)).size).toBe(30);
  expect(six.legs.every(l => l.from !== l.to)).toBe(true);
  const two = routeRequest(stopKeys(2), fields);
  expect(two.stops).toHaveLength(2);
  expect(two.legs.some(l => l.to === 'F' || l.from === 'F')).toBe(false);
});

test('local preview only sends selected address fields and service windows', () => {
  const fields = new FormData();
  fields.set('Aaddress', '1');
  fields.set('Baddress', '0');
  fields.set('AB', '25');
  const choices = [
    { postcode: '98000', street: 'Avenue du Port', houseNumber: '11', other: 'ignored' },
    { postcode: '98000', street: 'Place du Campanin', houseNumber: '3', other: 'ignored' }
  ];
  const request = localRequest(['A', 'B'], fields, choices);
  expect(request).not.toHaveProperty('legs');
  expect(request.stops[0].address).toEqual({ postcode: '98000', street: 'Place du Campanin', houseNumber: '3' });
  expect(request.stops[1].address.street).toBe('Avenue du Port');
  fields.set('Aaddress', '');
  expect(() => localRequest(['A', 'B'], fields, choices)).toThrow('Ort fehlt');
});
