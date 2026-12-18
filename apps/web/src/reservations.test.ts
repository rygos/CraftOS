import { expect, test } from 'vitest';
import { previousSteps, readiness, remaining, reservationUrl, type HeldStock, type ReservationHistory } from './reservations';

const reservation: HeldStock = {
  id: 'R', placeId: 'A', revision: 3, serial: null, batch: 'B', quantity: '5', picked: '2', initial: '7',
  issued: '2', released: '0', reason: 'Werkstatt', createdAt: '2026-01-21T11:00:00Z',
  order: { customerId: 'K', orderId: 'A', number: 'AU-207' }
};

test('shows exact unpicked fractions through the stock limit', () => {
  expect(remaining({ quantity: '0.3', picked: '0.2' })).toBe('0.1');
  expect(remaining({ quantity: '999999999.999999', picked: '999999999.999998' })).toBe('0.000001');
  expect(remaining({ quantity: '110', picked: '10' })).toBe('100');
  expect(remaining({ quantity: '7', picked: '7' })).toBe('0');
});

test('distinguishes partial and complete picking from order closure', () => {
  expect(readiness(reservation)).toBe('Teilweise bereit');
  expect(readiness({ ...reservation, picked: '0' })).toBe('Reserviert');
  expect(readiness({ ...reservation, picked: '5' })).toBe('Ausgabebereit');
  expect(readiness({ ...reservation, picked: '0', quantity: '0' })).toBe('Abgeschlossen');
});

test('keeps the query and closed flag across pages', () => {
  expect(reservationUrl('/r', { order: '  ', closed: false })).toBe('/r');
  expect(reservationUrl('/r', { order: ' A/B + C ', closed: true }, '2')).toBe('/r?order=A%2FB+%2B+C&closed=true&after=2');
});

test('refuses to combine unrelated, changed or noncontiguous reservation histories', () => {
  const page = (revision: number): ReservationHistory => ({
    reservation, earlier: revision === 1 ? null : revision, steps: [{ revision, action: 'pick',
      quantity: '1', recordedAt: reservation.createdAt, reason: 'Kiste', movement: null }]
  });
  const first = page(3);
  const next = page(2);
  expect(previousSteps(first, next).steps.map(row => row.revision)).toEqual([3, 2]);
  expect(() => previousSteps(first, page(1))).toThrow();
  expect(() => previousSteps(first, { ...next, reservation: { ...reservation, id: 'S' } })).toThrow();
  expect(() => previousSteps(first, { ...next, reservation: { ...reservation, revision: 4 } })).toThrow();
});
