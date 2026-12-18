import type { Page } from './catalog';
import type { Labels, Order } from './material';
import { placeName, type Place } from './warehouses';

export type HeldStock = Labels & {
  id: string; revision: number; placeId: string; order: Order; quantity: string; initial: string;
  picked: string; issued: string; released: string; reason: string; createdAt: string;
};
export type Reservations = Page<HeldStock>;
export const stepNames = {
  reserve: 'Reserviert', pick: 'Kommissioniert', 'put-back': 'Zurückgelegt', issue: 'Ausgegeben', release: 'Freigegeben'
};
export type PickAction = Exclude<keyof typeof stepNames, 'reserve'>;
export type ReservationHistory = {
  reservation: HeldStock; earlier: number | null;
  steps: { revision: number; action: keyof typeof stepNames; quantity: string; reason: string;
    recordedAt: string; movement: number | null }[];
};
export type Selection = { order: string; closed: boolean };
export const openReservations: Selection = { order: '', closed: false };

export function reservationUrl(path: string, search: Selection, after?: string) {
  const values = new URLSearchParams();
  if (search.order.trim()) values.set('order', search.order.trim());
  if (search.closed) values.set('closed', 'true');
  if (after) values.set('after', after);
  return path + (values.size ? '?' + values : '');
}

export function remaining(row: Pick<HeldStock, 'quantity' | 'picked'>) {
  const scaled = (amount: string) => {
    const [whole, fraction = ''] = amount.split('.');
    return BigInt(whole + fraction.padEnd(6, '0'));
  };
  const digits = (scaled(row.quantity) - scaled(row.picked)).toString().padStart(7, '0');
  return (digits.slice(0, -6) + '.' + digits.slice(-6)).replace(/\.?0+$/, '');
}

export function readiness(row: HeldStock) {
  if (row.quantity === '0') return 'Abgeschlossen';
  if (row.picked === '0') return 'Reserviert';
  return row.picked === row.quantity ? 'Ausgabebereit' : 'Teilweise bereit';
}

export function address(places: Place[], id: string) {
  const place = places.find(p => p.id === id);
  return place ? placeName(place) : 'Platz nicht verfügbar';
}

export function previousSteps(page: ReservationHistory, more: ReservationHistory) {
  const { id, revision } = page.reservation;
  if (more.reservation.id !== id || more.reservation.revision !== revision ||
      !page.earlier || more.steps[0]?.revision !== page.earlier - 1) throw 409;
  return { ...more, steps: [...page.steps, ...more.steps] };
}
