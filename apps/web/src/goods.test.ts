import { describe, expect, it } from 'vitest';
import { datesPath, deliveryPath, nextLotAction, type DuePage, type Lot, type Place } from './goods';

const destination: Place = {
  placeId: 'regal', accountId: 'konto', warehouse: 'KAI', name: 'Baustelle', kind: 'site', location: 'Halle',
  bin: 'A', binName: 'Montage', writable: true, serial: false, batch: false
};
const lot: Lot = {
  id: 'eingang', placeId: 'regal', slip: 'LS5', slipLine: 3, arrivedOn: '2026-03-04', quantity: '3.2',
  note: null, status: 'review', checks: [], posting: null, actor: 'Karin', recordedAt: '2026-03-04T10:00:00Z'
};
const rights = { receive: true, inspect: true, post: true };

describe('Wareneingang', () => {
  it('setzt Lieferfilter und nur vollständige Fortsetzungsmarken', () => {
    const page: DuePage = { today: '2026-03-04', next: 'id-2', nextDate: '2026-03-03', items: [] };
    const list = '/purchasing/companies/kiel/deliveries';
    expect(datesPath('kiel', 'open')).toBe(list);
    expect(datesPath('kiel', 'late', page)).toBe(list + '?late=true&date=2026-03-03&after=id-2');
    expect(datesPath('kiel', 'complete', { ...page, nextDate: null })).toBe(list + '?complete=true');
    expect(deliveryPath('kiel', 'o', 'd')).toBe('/purchasing/companies/kiel/orders/o/deliveries/d');
  });

  it('trennt Prüf- und Buchungsrechte und lässt gesperrte Ware nachprüfen', () => {
    expect(nextLotAction(lot, destination, rights)).toBe('check');
    expect(nextLotAction(lot, destination, { ...rights, inspect: false })).toBeUndefined();
    expect(nextLotAction({ ...lot, status: 'blocked' }, destination, rights)).toBe('check');
    expect(nextLotAction({ ...lot, status: 'rejected' }, destination, rights)).toBeUndefined();
    expect(nextLotAction(lot, { ...destination, writable: false }, rights)).toBeUndefined();
    const accepted: Lot = { ...lot, status: 'accepted' };
    expect(nextLotAction(accepted, destination, { ...rights, inspect: false })).toBe('post');
    expect(nextLotAction(accepted, destination, { ...rights, post: false })).toBeUndefined();
    expect(nextLotAction(accepted, { ...destination, accountId: null }, rights)).toBeUndefined();
    expect(nextLotAction({ ...accepted, posting: {
      actor: 'Eva', recordedAt: '2026-03-04T11:00:00Z', sequence: 3, serial: null, batch: null
    } }, destination, rights)).toBeUndefined();
  });
});
