import { describe, expect, it } from 'vitest';
import { canViewClaims, claimActions } from './claims';
import { datesPath, deliveryPath, nextLotAction, type DuePage, type Lot, type Place } from './goods';

const destination: Place = {
  placeId: 'regal', accountId: 'konto', warehouse: 'KAI', name: 'Baustelle', kind: 'site', location: 'Halle',
  bin: 'A', binName: 'Montage', writable: true, serial: false, batch: false
};
const lot: Lot = {
  id: 'eingang', placeId: 'regal', slip: 'LS5', slipLine: 3, arrivedOn: '2026-03-04', quantity: '3.2',
  note: null, status: 'review', checks: [], posting: null, actor: 'Karin', recordedAt: '2026-03-04T10:00:00Z'
};
const rights = { receive: true, inspect: true, post: true, claims: true };

describe('Wareneingang', () => {
  it('zeigt Reklamationen erst nach der Prüfung und gegebenenfalls dem echten Zugang', () => {
    const rejected: Lot = { ...lot, status: 'rejected' };
    const accepted: Lot = { ...lot, status: 'accepted' };
    expect(canViewClaims(lot, destination, rights)).toBe(false);
    expect(canViewClaims({ ...lot, status: 'blocked' }, destination, rights)).toBe(false);
    expect(canViewClaims(rejected, destination, { ...rights, claims: false })).toBe(false);
    expect(canViewClaims(rejected, { ...destination, writable: false }, rights)).toBe(true);
    expect(canViewClaims(accepted, destination, rights)).toBe(false);
    expect(canViewClaims(accepted, { ...destination, accountId: null }, rights)).toBe(true);
    expect(canViewClaims({ ...accepted, posting: {
      actor: 'Karin', recordedAt: lot.recordedAt, sequence: 3, serial: null, batch: null
    } }, destination, rights)).toBe(true);
  });

  it('trennt Rücksendung, Gutschrift und fremde Entscheidung', () => {
    const allowed = { edit: true, return: true, credit: true, approve: true };
    const task = { status: 'review', canReview: true } as const;
    expect(claimActions({ ...task, status: 'open' }, allowed)).toEqual(['dispatch', 'cancel']);
    expect(claimActions({ ...task, status: 'open' }, { ...allowed, return: false })).toEqual(['cancel']);
    expect(claimActions({ ...task, status: 'returned' }, allowed)).toEqual(['credit']);
    expect(claimActions({ ...task, status: 'declined' }, allowed)).toEqual(['credit']);
    expect(claimActions({ ...task, canReview: false }, allowed)).toEqual([]);
    expect(claimActions(task, { ...allowed, approve: false })).toEqual([]);
    expect(claimActions(task, allowed)).toEqual(['approve', 'decline']);
    expect(claimActions({ ...task, status: 'approved' }, allowed)).toEqual([]);
    expect(claimActions({ ...task, status: 'cancelled' }, allowed)).toEqual([]);
  });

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
