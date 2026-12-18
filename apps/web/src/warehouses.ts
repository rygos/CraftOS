import type { Entry, Page } from './catalog';
import type { Journal } from './material';
import type { StockHistory } from './stock';

export const warehouseTypes = { main: 'Hauptlager', outside: 'Außenlager', vehicle: 'Fahrzeuglager', site: 'Baustellenlager' };
export const accessNames = { none: 'Kein Zugriff', read: 'Nur lesen', book: 'Lesen und buchen' };
export const movementNames = {
  in: 'Zugang', out: 'Abgang', consign: 'Konsignation einlagern', take: 'Ins Eigentum übernehmen', return: 'An Lieferanten zurückgeben'
};
export type MovementKind = keyof typeof movementNames;
export type Branch = { id: string; code: string; name: string };
export type WarehouseRow = Branch & {
  kind: keyof typeof warehouseTypes; branch: Branch; assignment: string | null;
  writable: boolean; locations: number; places: number; accounts: number;
};
export type StorageRights = {
  manage: boolean; mark: boolean; approve: boolean; permit: boolean; consign: boolean; suppliers: boolean; counts: boolean;
};
export type WarehouseIndex = {
  rights: StorageRights; branches: Branch[]; warehouses: WarehouseRow[]; unassigned: string[]; structured: boolean;
};
type Change = { revision: number; reason: string; recordedAt: string };
export type Permit = Change & { allowed: boolean };
export type Place = Branch & { location: string; locationName: string; initial: boolean; permit: Permit | null };
export type Safety = Change & {
  number: string; name: string; reference: string | null; information: string | null; approved: boolean;
};
export type WarehousePermission = {
  member: { membershipId: string; name: string }; revision: number; access: keyof typeof accessNames;
  reason: string | null; recordedAt: string | null;
};
type VendorStock = { supplierId: string | null; number: string | null; name: string | null; quantity: string };
type BinStock = { placeId: string; own: string; consignments: VendorStock[] };
export type ArticleStock = {
  id: string; warehouse: string; article: { productId: string; variantId: string; number: string; name: string; variant: string };
  unit: string; sequence: number; onHand: string; reserved: string; available: string;
  limits: Pick<StockHistory['balance']['limits'], 'target' | 'enabled' | 'revision'>;
};
export type RefillSource = {
  accountId: string; warehouse: string; name: string; sequence: number; revision: number; supply: string; quantity: string;
};
export type RefillAdvice = {
  missing: string; status: 'ready' | 'partial' | 'safety' | 'unavailable' | 'restricted'; source: RefillSource | null;
};
export type StoredArticle = { stock: ArticleStock; hazard: Safety | null; quantities: BinStock[]; refill: RefillAdvice | null };
export type WarehouseView = Page<StoredArticle> & { warehouse: WarehouseRow; places: Place[] };
export type StockCard = { item: StoredArticle; history: StockHistory; journal: Journal };
export type WarehouseStart = { company: string; index: WarehouseIndex; view?: WarehouseView };
export type WarehouseAction = <T>(path: string, body: object, success: string, invalid: string,
  done: (response: T) => Promise<void>, conflict?: string) => void;

export const warehousePath = (company: string) => '/inventory/companies/' + company + '/warehouses';
export const branchName = (branch: Branch) => branch.code + ' · ' + branch.name;
export const placeName = (place: Place) => place.location + ' / ' + place.code + ' · ' + place.name;
export const labelOf = (stock: ArticleStock) => stock.article.number + ' · ' + stock.article.variant + ' · ' + stock.unit;
export const isReceipt = (kind: MovementKind) => kind === 'in' || kind === 'consign' || kind === 'take';
export const safetyState = (sheet: Safety) => sheet.approved ? 'Freigegeben'
  : sheet.information ? 'Freigabe ausstehend' : 'Sicherheitsinformation fehlt';

export function findWarehouses(rows: WarehouseRow[], query: string, branch: string) {
  const tokens = query.trim().toLocaleLowerCase('de-DE').split(/\s+/);
  return rows.filter(row => {
    if (branch && row.branch.id !== branch) return false;
    const label = [branchName(row), branchName(row.branch), warehouseTypes[row.kind], row.assignment].join(' ').toLocaleLowerCase('de-DE');
    return tokens.every(token => label.includes(token));
  });
}

export function eligiblePlaces(item: StoredArticle, places: Place[], kind: MovementKind) {
  return places.filter(place => {
    const row = item.quantities.find(q => q.placeId === place.id);
    if (kind === 'out') return !!row && row.own !== '0';
    if (item.hazard && isReceipt(kind) && !(item.hazard.approved && place.permit?.allowed)) return false;
    return kind === 'in' || kind === 'consign' || !!row?.consignments.some(v => v.supplierId);
  });
}

export function suppliersAt(item: StoredArticle, placeId: string): Entry[] {
  return item.quantities.find(q => q.placeId === placeId)?.consignments.flatMap(v =>
    v.supplierId && v.number && v.name ? [{ id: v.supplierId, number: v.number, name: v.name }] : []) ?? [];
}

export function mergeWarehouse(page: WarehouseView, next: WarehouseView): WarehouseView {
  if (page.warehouse.id !== next.warehouse.id) throw 409;
  const seen = new Set(page.items.map(row => row.stock.id));
  return { ...next, items: [...page.items, ...next.items.filter(row => !seen.has(row.stock.id))] };
}
