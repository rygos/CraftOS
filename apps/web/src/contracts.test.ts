import { expect, test } from 'vitest';
import { compareLines, covers, lineTotal, money, shift, type Guarantee, type Retention } from './contracts';

test('adds complete line amounts in cents above the safe integer range', () => {
  expect(lineTotal(['0,10', '004.2', '1'])).toBe('5.30');
  expect(lineTotal(['90071992547409.91', '0,02'])).toBe('90071992547409.93');
  expect(lineTotal(['999999999999998,99', '0.01'])).toBe('999999999999999.00');
  expect(lineTotal(['999999999999999', '0.01'])).toBeNull();
  expect(money('-90071992547409.93', 'EUR')).toBe('-90.071.992.547.409,93 EUR');
});

test('rejects incomplete or nonpositive amounts instead of estimating the total', () => {
  expect(lineTotal([])).toBeNull();
  for (const invalid of ['', '0.00', '0.001', '-33', '+2', '.2', '3,', '1e3', '2.0,1', '1.000,00']) {
    expect(lineTotal(['100', invalid])).toBeNull();
  }
});

test('shows direction and units for calendar changes', () => {
  expect(shift(0)).toBe('Termin unverändert');
  expect(shift(-1)).toBe('1 Tag früher');
  expect(shift(2)).toBe('2 Tage später');
});

test('only offers unused guarantees with full coverage on the business date', () => {
  const agreement = { reference: 'H-21', actorId: 'owner', recordedAt: '2026-03-01T10:00:00Z' };
  const hold: Retention = { id: 'h', from: '2026-03-01', until: '2027-03-01', amount: '90071992547409.93',
    guaranteeId: null, agreement, release: null, payout: null, paidOn: null };
  const guarantee: Guarantee = { ...hold, id: 'g', holdId: null, recordedAt: agreement.recordedAt,
    recordedBy: agreement.actorId, returned: null };
  expect(covers(guarantee, hold, hold.from)).toBe(true);
  expect(covers(guarantee, hold, hold.until)).toBe(true);
  expect(covers({ ...guarantee, amount: '90071992547409.92' }, hold, hold.from)).toBe(false);
  expect(covers({ ...guarantee, holdId: 'other' }, hold, hold.from)).toBe(false);
  expect(covers({ ...guarantee, returned: agreement }, hold, hold.from)).toBe(false);
  expect(covers({ ...guarantee, until: '2027-02-28' }, hold, hold.from)).toBe(false);
  expect(covers(guarantee, hold, '2026-02-28')).toBe(false);
  expect(covers(guarantee, hold, '2027-03-02')).toBe(false);
});

test('matches repeated lines once and distinguishes insertion, removal and adjustment', () => {
  const same = { name: 'Schelle', quantity: '1', unit: 'Stk', net: '8.00' };
  const labels = compareLines([same, { ...same, net: '7.00' }, { ...same, name: 'Kabel' }],
    [{ ...same, net: '10.00' }, same, { ...same, name: 'Leuchte' }, same]);
  expect(labels.before).toEqual(['', 'Geändert', 'Entfällt']);
  expect(labels.after).toEqual(['Geändert', '', 'Neu', 'Neu']);
});
