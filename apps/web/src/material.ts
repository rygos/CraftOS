import type { Page } from './catalog';
import { decimalText, type Movement } from './stock';
import { movementNames, type Place, type Safety } from './warehouses';

export const actionNames = {
  'move-out': 'Umlagerung · Abgang', 'move-in': 'Umlagerung · Zugang', rest: 'Restmaterial',
  'reverse-in': 'Korrektur · Zugang storniert', 'reverse-out': 'Korrektur · Abgang storniert'
};
export type MovementAction = keyof typeof actionNames;
export type Labels = { batch: string | null; serial: string | null };
export type Tracking = { revision: number; serial: boolean; batch: boolean; reason: string; recordedAt: string };
export type LabelStock = Labels & { placeId: string; supplierId: string | null; free: string; quantity: string };
export type Destination = { accountId: string; warehouse: string; name: string; sequence: number; places: Place[] };
export type Order = { orderId: string; customerId: string; number: string };
export type JournalLine = {
  accountId: string; warehouse: string; unit: string; entry: Movement;
  related: { accountId: string; warehouse: string; sequence: number } | null;
  order: Order | null; returnable: string | null; reversible: boolean;
  origins: { warehouse: string; sequence: number; quantity: string }[];
};
export type Journal = Page<JournalLine> & {
  tracking: Tracking | null; canChangeTracking: boolean; destinations: Destination[]; labels: LabelStock[];
  rights: { orders: boolean; correct: boolean; value: boolean; editPrice: boolean; reserve: boolean };
};
export type PriceVersion = { revision: number; unitCost: string; reason: string; recordedAt: string };
export type Receipt = { accountId: string; warehouse: string; sequence: number };
export type Valuation = {
  day: string; unit: string; quantity: string; missing: string; pricedValue: string; total: string | null;
  layers: { accountId: string | null; warehouse: string | null; sequence: number | null;
    quantity: string; unitCost: string | null }[];
};
export type JournalFilters = { serial: string; batch: string; order: string };
export const emptyFilters: JournalFilters = { serial: '', batch: '', order: '' };
export const movementTitle = (entry: Movement) => entry.action ? actionNames[entry.action] : movementNames[entry.kind];
export const markings = ({ serial, batch }: Labels) => [serial && 'Serie ' + serial, batch && 'Charge ' + batch].filter(Boolean).join(' · ');
export const trackingName = (rule: Tracking | null) => rule?.serial ? rule.batch ? 'Seriennummer und Charge' : 'Seriennummer'
  : rule?.batch ? 'Charge' : 'Ohne Kennzeichenpflicht';
export const journalUrl = (base: string, search: JournalFilters, before?: string) => {
  const values = new URLSearchParams();
  if (search.serial.trim()) values.set('serial', search.serial.trim());
  if (search.batch.trim()) values.set('batch', search.batch.trim());
  if (search.order.trim()) values.set('order', search.order.trim());
  if (before) values.set('before', before);
  return base + '/journal' + (values.size ? '?' + values : '');
};
export const combineJournal = (current: Journal, more: Journal): Journal => {
  const key = (item: JournalLine) => item.accountId + '/' + item.entry.sequence;
  const seen = new Set(current.items.map(key));
  const next = new Map(more.destinations.map(site => [site.accountId, site.sequence]));
  if (current.destinations.some(site => next.get(site.accountId) !== site.sequence) ||
      current.rights.orders !== more.rights.orders) throw 409;
  return { ...more, items: [...current.items, ...more.items.filter(item => !seen.has(key(item)))] };
};
export const usable = (labels: LabelStock[], placeId: string, supplierId: string | null) =>
  labels.filter(label => label.placeId === placeId && label.supplierId === supplierId && label.free !== '0');
export const labelCaption = (label: LabelStock, unit: string) =>
  [markings(label), decimalText(label.free) + ' ' + unit + ' frei'].filter(Boolean).join(' · ');
export function destinations(rows: Destination[], hazard: Safety | null, excluded?: string) {
  return rows.map(row => ({ ...row, places: row.places.filter(place => place.id !== excluded &&
    (!hazard || hazard.approved && place.permit?.allowed)) })).filter(row => row.places.length);
}
export function selectedSite(rows: Destination[], placeId: string) {
  const site = rows.find(row => row.places.some(p => p.id === placeId));
  return site ? { accountId: site.accountId, placeId, sequence: site.sequence } : undefined;
}
export function orderRef(value: string) {
  const [customerId, orderId] = value.split('/');
  return orderId && customerId ? { customerId, orderId } : undefined;
}
