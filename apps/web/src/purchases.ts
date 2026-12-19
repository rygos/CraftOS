import type { Page } from './catalog';
import type { StockControls } from './stock';
import type { Company, SupplyItem, SupplierIndex } from './suppliers';
import type { Tone } from './design';
import { money } from './contracts';

export type Rights = {
  edit: boolean; plans: boolean; projects: boolean; manageLimit: boolean; approve: boolean;
  unlimited: boolean; send: boolean; testSupplier: boolean; testEnabled: boolean;
  receipts: boolean; projectReceipts: boolean; inquiries: boolean;
};
export type PurchaseAccess = { companies: Company[]; today: string; rights: Rights };
export type Limit = { revision: number; amount: string; reason: string; actor: string; recordedAt: string };
export type Project = { customerId: string; projectId: string; name: string; number: string };
export type Material = { id: string; name: string; quantity: string; unit: string; source: string; allocated: boolean };
export type Plan = { project: Project; revision: number; items: Material[] };
export type Demand = {
  id: string; requestId: string; supplierId: string; supplierNumber: string; supplier: string;
  article: { productId: string; number: string; name: string; supplierItem: string; variant: SupplyItem['variants'][number] | null };
  warehouse: string | null; project: Project | null; plan: Material | null; planRevision: number | null;
  shopSource: { cartId: string; position: number; issued: string; netPrice: string; priceBasis: string;
    notice: string | null; protocol: string | null; reference: string | null } | null;
  quantity: string; unit: string; unitNet: string; neededBy: string; recordedAt: string; actor: string;
};
export type Receipt = { demand: Demand; orderId: string | null };
export type PurchaseStatus = 'draft' | 'approved' | 'uncertain' | 'sent' | 'confirmed' | 'declined';
type Kind = 'stock' | 'project' | 'combined';
type Summary = { id: string; number: string; supplier: string; orderDate: string; kind: Kind; status: PurchaseStatus;
  net: string; revision: number; lines: number };
export type Board = { access: PurchaseAccess; limit: Limit | null; open: Page<Demand>; orders: Page<Summary> };
export type Revision = {
  revision: number; orderDate: string; kind: Kind; note: string | null; net: string; currency: 'EUR';
  supplier: { id: string; number: string; name: string; revision: number };
  agreement: { reference: string; revision: number; discount: string; terms: string } | null;
  lines: { position: number; demand: Demand; net: string }[];
};
type Event = {
  edi: { profile: string; state: 'sent' | 'clarify' | 'processed'; response: string | null; order: string | null } | null;
  sequence: number; revision: number; actor: string; recordedAt: string; status: PurchaseStatus;
  reason: string | null; limit: string | null; reference: string | null;
};
export type Order = {
  id: string; companyId: string; number: string; events: Event[]; versions: Revision[]; rights: Rights; limit: Limit | null;
  transmission: { reference: string; revision: number; recipient: string; digest: string; sentAt: string; payload: string } | null;
};
export type Intake = { suppliers: SupplierIndex; projects?: Page<Project> };
export type Office = StockControls & { company: string; name: string };
export const purchasesPath = (company: string) => '/purchasing/companies/' + company;
export const euros = (value: string) => money(value, 'EUR');
export const units = (row: { quantity: string; unit: string }) => row.quantity.replace('.', ',') + ' ' + row.unit;
export const origin = (row: Demand) => row.project
  ? row.project.number + ' · ' + row.project.name : 'Lager ' + row.warehouse;
export const types: Record<Kind, string> = { stock: 'Lager', project: 'Projekt', combined: 'Sammelbestellung' };
export const states: Record<PurchaseStatus, [string, Tone]> = {
  draft: ['Entwurf', 'neutral'], approved: ['Freigegeben', 'success'], uncertain: ['Versand unklar', 'warning'],
  sent: ['Gesendet', 'neutral'], confirmed: ['Bestätigt', 'success'], declined: ['Abgelehnt', 'danger'],
};

export function canApprove(order: Order) {
  return order.events[0].status === 'draft' && order.rights.approve &&
    (order.rights.unlimited || !!order.limit &&
      BigInt(order.versions[0].net.replace('.', '')) <= BigInt(order.limit.amount.replace('.', '')));
}
