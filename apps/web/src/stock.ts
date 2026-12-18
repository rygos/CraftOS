import type { CatalogControls, Page, ProductView } from './catalog';
import { products } from './catalog';
import type { MovementAction, Labels } from './material';
import type { MovementKind } from './warehouses';
import type { Tone } from './design';
import type { ProtectedApi } from './SignInPanel';
import { suppliersPath, type Company, type SupplierIndex, type SupplierSummary } from './suppliers';

export type StockAccess = { companies: Company[]; levels: boolean; post: boolean; prepare: boolean };
export type StockErrors = { conflict: string; interrupted: string; activity?: string };
export type StockControls = Omit<CatalogControls, 'run'> & {
  run: (action: () => Promise<void>, success: string, invalid?: string, failure?: StockErrors) => Promise<void>;
};
export type Warehouse = StockControls & { company: string; name: string };
export type Thresholds = { minimum: string; reorder: string; target: string; enabled: boolean };
type Snapshot = Thresholds & { revision: number; reason: string; recordedAt: string };
export type Stock = Thresholds & {
  id: string; productId: string; variantId: string; number: string; name: string; variant: string; warehouse: string;
  unit: string; policy: number; sequence: number; onHand: string; reserved: string; available: string;
};
export type Movement = Labels & {
  action: MovementAction | null;
  sequence: number; kind: MovementKind; quantity: string; reason: string; recordedAt: string;
  address: { placeId: string; location: string; code: string; supplierNumber: string | null; supplierName: string | null;
    safetyRevision: number | null; permitRevision: number | null } | null;
};
export type StockHistory = {
  balance: { sequence: number; limits: Snapshot };
  warehouseId: string | null; writable: boolean;
  movements: Movement[]; earlier: number | null; policies: Snapshot[];
};
export type Proposal = {
  stock: Stock; incoming: string; pending: string; projected: string; suggested: string;
  status: 'needed' | 'enough' | 'covered' | 'unit' | 'paused'; belowMinimum: boolean;
};
export type StockPage = Page<Proposal>;
export type Statement = { row: Proposal; history: StockHistory };
export type Source = { id: string; name: string; number: string; item: string };

export const stockPath = (company: string) => '/inventory/companies/' + company + '/levels';
export const decimalText = (value: string) => value.replace('.', ',');
export const amount = (quantity: string, stock: Stock) => decimalText(quantity) + ' ' + stock.unit;
export const articleName = (stock: Stock) => stock.number + ' · ' + stock.variant + ' · ' + stock.warehouse;
export const states: Record<Proposal['status'], [string, Tone, string]> = {
  needed: ['Nachbestellen', 'warning', 'Der Planbestand liegt am Meldebestand oder darunter. Der Vorschlag füllt bis zum Ziel auf.'],
  enough: ['Ausreichend', 'success', 'Die verfügbare Menge liegt über dem Meldebestand.'],
  covered: ['Eingeplant', 'neutral', 'Der Einkauf deckt den Bedarf bereits. Prüfen Sie offene Positionen unter „Bestellungen“.'],
  unit: ['Einheit prüfen', 'danger', 'Offene Positionen haben abweichende Einheiten. Prüfen Sie diese unter „Bestellungen“. Der Vorschlag ist gesperrt.'],
  paused: ['Pausiert', 'neutral', 'Die Bedarfsermittlung ist für diesen Lagerartikel ausgeschaltet.']
};

export function appendPage(page: StockPage, more: StockPage): StockPage {
  const known = new Set(page.items.map(row => row.stock.id));
  return { items: [...page.items, ...more.items.filter(row => !known.has(row.stock.id))], next: more.next };
}

export function unchanged(stock: Pick<Stock, 'sequence' | 'policy'>, history: Pick<StockHistory, 'balance'>) {
  return history.balance.sequence === stock.sequence && history.balance.limits.revision === stock.policy;
}

export async function sources(api: ProtectedApi, stock: Pick<Stock, 'productId' | 'variantId'>): Promise<Source[]> {
  const product = await api<ProductView>(products + '/' + stock.productId);
  if (!product.variants.some(v => v.id === stock.variantId && !v.retired)) return [];
  const matches = new Map<string, SupplierSummary>();
  const numbers = new Set(product.suppliers.map(link => link.supplier));
  let after: string | null = null;
  while (matches.size < numbers.size) {
    const page: SupplierIndex = await api(suppliersPath + (after ? '?after=' + after : ''));
    for (const row of page.items) if (numbers.has(row.number)) matches.set(row.number, row);
    if (!page.next || after === page.next) break;
    after = page.next;
  }
  return product.suppliers.flatMap(link => {
    const row = matches.get(link.supplier);
    return row?.active ? [{ id: row.id, name: row.name, number: row.number, item: link.number }] : [];
  });
}
