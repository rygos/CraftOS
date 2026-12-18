import type { Tone } from './design';
import { purchasesPath, type Demand } from './purchases';

export type DeliveryFilter = 'open' | 'late' | 'complete';
export type Due = {
  orderId: string; demandId: string; position: number; number: string; supplier: string; article: string; variant: string | null;
  destination: string; site: boolean; unit: string; ordered: string; remaining: string;
  neededBy: string; expectedOn: string; late: boolean;
};
export type DuePage = { today: string; items: Due[]; next: string | null; nextDate: string | null };
export type Place = {
  placeId: string; accountId: string | null; warehouse: string; name: string; kind: string; location: string;
  bin: string; binName: string; writable: boolean; serial: boolean; batch: boolean;
};
type Note = { actor: string; recordedAt: string };
type Verdict = 'blocked' | 'accepted' | 'rejected';
type Check = Note & { revision: number; status: Verdict; reason: string };
type PromiseDate = Note & { revision: number; expectedOn: string; reason: string };
export type Lot = Note & {
  id: string; placeId: string; slip: string; slipLine: number; arrivedOn: string; quantity: string;
  note: string | null; status: 'review' | Verdict; checks: Check[];
  posting: Note & { sequence: number; serial: string | null; batch: string | null } | null;
};
export type Delivery = {
  orderId: string; number: string; orderDate: string; today: string; position: number; demand: Demand;
  rights: { receive: boolean; inspect: boolean; post: boolean; claims: boolean }; promises: PromiseDate[]; expectedOn: string;
  remaining: string; received: string; checking: string; blocked: string; accepted: string; rejected: string;
  places: Place[]; receipts: Lot[]; restricted: boolean;
};

export const filters: Record<DeliveryFilter, string> = {
  open: 'Offene Mengen', late: 'Überfällig', complete: 'Vollständig geliefert'
};
export const qualities: Record<Lot['status'] | 'posted', [string, Tone]> = {
  review: ['Zu prüfen', 'warning'], accepted: ['Freigegeben', 'success'], blocked: ['Gesperrt', 'danger'],
  rejected: ['Abgewiesen', 'neutral'], posted: ['Gebucht', 'success']
};
export const deliveryPath = (company: string, order: string, demand: string) =>
  purchasesPath(company) + '/orders/' + order + '/deliveries/' + demand;
export const address = (p: Place) => p.warehouse + ' · ' + p.location + ' / ' + p.bin + ' · ' + p.binName;
export const documentLabel = (lot: Lot) => lot.slip + ' · Pos. ' + lot.slipLine;
export const quantity = (amount: string, unit: string) => amount.replace('.', ',') + ' ' + unit;

export function datesPath(company: string, filter: DeliveryFilter, page?: DuePage) {
  const params = new URLSearchParams();
  if (filter !== 'open') params.set(filter, 'true');
  if (page?.next && page.nextDate) {
    params.set('date', page.nextDate);
    params.set('after', page.next);
  }
  return purchasesPath(company) + '/deliveries' + (params.toString() ? '?' + params : '');
}

export function nextLotAction(lot: Lot, place: Place, rights: Delivery['rights']) {
  if (!place.writable || lot.posting || lot.status === 'rejected') return;
  if (lot.status === 'accepted') return place.accountId && rights.post ? 'post' : undefined;
  return rights.inspect ? 'check' : undefined;
}
