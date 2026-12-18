import type { Entry, Page } from './catalog';

export type Company = { id: string; name: string };
export type SupplierSummary = Entry & { city: string; active: boolean };
export type SupplierIndex = Page<SupplierSummary> & {
  companies: Company[];
  rights: { edit: boolean; rate: boolean; readAgreements: boolean; editAgreements: boolean; catalog: boolean };
  today: string;
};

type Change = { revision: number; recordedAt: string; actor: string };
export type Details = {
  name: string; street: string; postalCode: string; city: string; country: string; contact: string | null;
  phone: string | null; email: string | null; active: boolean;
};
export type Master = {
  id: string; number: string; versions: (Change & { details: Details; reason: string | null })[];
};
export type Review = Change & {
  ratedOn: string; quality: number; punctuality: number; service: number; note: string; score: number;
};
export type Agreement = Change & {
  reference: string; validFrom: string; validThrough: string; terms: string;
  discount: string; reason: string; withdrawn: boolean;
};
export type Profile = Master & {
  companyId: string; on: string; reviews: Review[]; rating: Review | null;
  agreements?: { effective: Agreement | null; history: Agreement[] };
};
export type Scope = { company: string; on: string };
export type SupplyItem = Entry & { supplierNumber: string; variants: { id: string; code: string; name: string }[] };
export type Editor = { kind: 'details' } | { kind: 'rate' } | { kind: 'agreement'; current?: Agreement }
  | { kind: 'withdraw'; current: Agreement };

export const suppliersPath = '/purchasing/suppliers';
export const profilePath = (company: string, id: string) => '/purchasing/companies/' + company + '/suppliers/' + id;
export const score = (rating: Review) => rating.score.toLocaleString('de-DE', { minimumFractionDigits: 2 });
export const discount = (contract: Agreement) => contract.discount.replace('.', ',') + ' %';
export const evidenceTime = (time: string) => new Date(time).toLocaleString('de-DE', { dateStyle: 'medium', timeStyle: 'short' });
export const criteria = [
  ['quality', 'Qualität'], ['punctuality', 'Termintreue'], ['service', 'Service']
] as const;
