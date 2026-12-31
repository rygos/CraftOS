import type { PaymentPlan, PaymentSummary, PaymentView } from './payments';
import type { Correction, CorrectionAccount } from './corrections';
import type { ElectronicFormat } from './electronic';
import type { Assessment, TaxWindow, TaxMode } from './invoiceTax';
import type { Account, Settlement, Stage } from './progressBilling';
import type { CatalogControls } from './catalog';
import { money } from './contracts';
import type { Company } from './sales';

export type BillingCompany = Company;
export type BillingIndex = {
  companies: BillingCompany[]; today: string; timeZone: string;
  rights: { configure: boolean; verify: boolean; edit: boolean; approve: boolean; issue: boolean;
    plans: boolean; process: boolean; dispatch: boolean; recordPayments: boolean; publishTaxRules: boolean; assessTax: boolean;
    createFormat: boolean; readIncoming: boolean; receiveIncoming: boolean; downloadIncoming: boolean;
    transferIncoming: boolean; readPurchases: boolean; correct: boolean;
    managePayments: boolean; connectPayments: boolean; manageReminders: boolean; sendReminders: boolean; simulatePayments: boolean };
};
export type Address = { street: string; postalCode: string; city: string; country: string };
export type Rule = {
  policy?: TaxWindow;
  revision: number; effective: string; version: string; paymentDays: number; taxBasisPoints: number;
  approvalRequired: boolean; autoDispatch: boolean; evidence: string; verifiedAt: string; verifiedBy: string;
  seller: { name: string; address: Address; vatId: string; contact: string; phone: string; email: string; iban: string };
};
export type DraftRule = Pick<Rule, 'revision' | 'effective' | 'version' | 'taxBasisPoints' |
  'paymentDays' | 'approvalRequired' | 'autoDispatch'> & {
  policy?: Pick<TaxWindow, 'through' | 'regime' | 'requireOrderReference'> | null;
};
export type Party = {
  customerId: string; customerRevision: number; recipientId: string; recipientRevision: number;
  number: string; name: string; kind: 'business' | 'private'; addressId: string; address: Address;
};
export const channels = {
  b2b: 'Unternehmen · XRechnung', b2g: 'Bund · XRechnung mit Leitweg-ID', b2c: 'Privatperson · PDF',
};
export type Route = {
  revision: number; party: Party; kind: keyof typeof channels; email: string; buyerReference: string;
  vendorNumber: string | null; evidence: string; verifiedBy: string; verifiedAt: string;
};
export type Order = {
  customerId: string; orderId: string; companyId: string; contractId: string; number: string; title: string;
  edition: number; agreedDate: string; net: string; lines: { name: string; quantity: string; unit: string; net: string }[];
};
export type Source = { fileId: string | null; order: Order; recipient: { party: Party; route: Route | null; current: boolean } };
export type Terms = {
  plan?: PaymentPlan;
  correction?: Correction;
  settlement?: Settlement;
  tax?: Assessment;
  order: Order; route: Route; rule: Rule; serviceDate: string; subject: string; note: string | null;
  orderReference: string | null; months: number; until: string | null; propertyService: boolean;
  totals: { net: string; rate: string; tax: string; gross: string; payable: string };
};
// Direct fields persisted by InvoiceRules.Terms. Calculated financial values stay server-owned.
export type SubmittedTerms = Pick<Terms, 'subject' | 'serviceDate' | 'months' | 'propertyService' |
  'orderReference' | 'note' | 'until'> & { ruleRevision: number };
export const states = {
  draft: 'Entwurf', submitted: 'Zur Prüfung', approved: 'Freigegeben', rejected: 'Abgelehnt',
  issued: 'Ausgestellt', cancelled: 'Storniert', active: 'Aktiv', paused: 'Pausiert',
};
export const actions = {
  draft: 'Angelegt', edit: 'Bearbeitet', submit: 'Eingereicht', approve: 'Freigegeben',
  cancel: 'Storno vorbereitet', replace: 'Korrektur vorbereitet', withdraw: 'Entwurf zurückgezogen',
  reject: 'Abgelehnt', issue: 'Ausgestellt', pause: 'Pausiert', resume: 'Fortgesetzt', run: 'Fälligkeiten verarbeitet',
};
export type InvoiceAction = Exclude<keyof typeof actions, 'draft' | 'edit' | 'cancel' | 'replace' | 'withdraw'>;
type Review = { revision: number; actorId: string; reason: string; digest: string; occurredAt: string };
type Stop = Review & { action: keyof typeof actions; status: keyof typeof states;
  tax?: { ruleRevision: number; mode: 'default' | TaxMode; reason: string | null; gross: string; laborPositions: number[] } };
export const deliveryStatus = {
  received: 'Empfang bestätigt', unavailable: 'Testpostfach nicht erreichbar',
  receipt_pending: 'Empfangsbestätigung ausstehend', route_changed: 'Empfängerdaten geändert',
};
export type Evidence = {
  hybrid: ElectronicFormat | null;
  document: { id: string; number: string; revision: number; issuedOn: string; dueOn: string; terms: Terms;
    approval: Review | null; issuedBy: string; issuedAt: string };
  digest: string; format: 'pdf' | 'ubl';
  receipt: { receiptId: string; destination: string; receivedAt: string; digest: string } | null;
  attempts: { attempt: number; status: keyof typeof deliveryStatus; actorId: string; occurredAt: string }[];
};
export type FileState = {
  account?: PaymentView | null;
  corrections: CorrectionAccount | null;
  balance: Account | null;
  id: string; revision: number; status: keyof typeof states; digest: string; terms: Terms; preparedBy: string;
  approval: Review | null; nextDate: string | null; history: Stop[]; invoices: Evidence[];
};
export type InvoiceRow = {
  payment: PaymentSummary | null;
  id: string; status: keyof typeof states; orderNumber: string; subject: string; recipient: string; gross: string;
  kind: 'standard' | 'recurring' | Stage | Correction['kind']; lastNumber: string | null; nextDate: string | null; updatedAt: string;
};
export type InvoicePage = { items: InvoiceRow[]; next: string | null; rules: Rule[]; lastSequence: number };
export type BillingControls = CatalogControls & {
  index: BillingIndex; actor: string; path: string; company: BillingCompany; page: InvoicePage; back: () => void;
};

export const companyPath = (company: string) => '/billing/companies/' + company;
export const sourcePath = (path: string, customer: string, order: string) =>
  path + '/customers/' + customer + '/orders/' + order;
export const eur = (value: string) => money(value, 'EUR');
export const address = (data: Address) => [data.street, data.postalCode + ' ' + data.city, data.country].join(' · ');
export const interval = (months: number) => months === 1 ? 'Monatlich' : months === 3 ? 'Vierteljährlich'
  : months === 6 ? 'Halbjährlich' : months === 12 ? 'Jährlich' : 'Einmalig';
export function applicable<T extends DraftRule>(rules: T[], date: string) {
  const rule = rules.find(r => r.effective <= date);
  return rule?.policy && rule.policy.through < date ? undefined : rule;
}
export const latestRevision = (rules: Rule[]) => rules.reduce((revision, r) => Math.max(revision, r.revision), 0);
export const tone = (status: keyof typeof states) => status === 'rejected' ? 'danger' : status === 'submitted' ||
  status === 'paused' || status === 'cancelled' ? 'warning' : status === 'draft' ? 'neutral' : 'success';

// Match the server's one-rate, half-up calculation without converting cents to binary fractions.
export function preview(net: string, basisPoints: number) {
  const cents = BigInt(net.replace('.', ''));
  const tax = (cents * BigInt(basisPoints) + 5000n) / 10000n;
  const amount = (n: bigint) => n / 100n + '.' + String(n % 100n).padStart(2, '0');
  return { net, tax: amount(tax), gross: amount(cents + tax), payable: amount(cents + tax), rate: String(basisPoints / 100) };
}
