import type { Customer, CrmControls } from './customers';
import type { ProtectedApi } from './SignInPanel';

export type ActivityRights = {
  readProjects: boolean; editProjects: boolean; readOrderBasis: boolean;
  manageOrderNumbers: boolean; confirmOrders: boolean; sendOrderConfirmations: boolean;
  readProjectTime: boolean; readProjectCosts: boolean; maintainProjectValues: boolean; authorizeProjectValues: boolean;
  manageContractors: boolean; closeProjects: boolean; manageDeadlines: boolean; reviewDeadlines: boolean;
  readInternalTasks: boolean; editInternalTasks: boolean;
  readHistory: boolean; readOrders: boolean; editOrders: boolean; readMessages: boolean; editMessages: boolean;
  readTenantMessages: boolean; editTenantMessages: boolean;
  readNotes: boolean; editNotes: boolean; readPrices: boolean; editPrices: boolean; readPipeline: boolean;
  editPipeline: boolean; checkCredit: boolean; readFeedback: boolean; editFeedback: boolean; shareCase: boolean;
};
export type SalesProps = CrmControls & {
  readonly file: (path: string) => Promise<Blob>; readonly addresses: boolean;
  readonly customer: Customer; readonly rights: ActivityRights; readonly source: ProtectedApi;
};
export type Page<T> = { items: T[]; next: string | null };
export type Company = { id: string; name: string };
export type Entry = {
  id: string; kind: 'customer' | 'note' | 'order' | 'message'; at: string; title: string;
  revision: number; companyId: string | null;
};
export type Feed = {
  companies: Company[]; events: Entry[]; total: number;
  next: { before: string; beforeId: string; beforeRevision: number } | null;
};
export type InternalTask = {
  id: string; title: string; due: string; responsible: { userId: string; name: string };
  createdAt: string; completedAt: string | null; messageId: string | null; canFinish: boolean;
};
export type Note = { id: string; body: string; private: boolean; occurredAt: string };
export type Group = { id: string; code: string; label: string };
export type Stage = 'new' | 'qualified' | 'proposal' | 'won' | 'lost';
export type Lead = {
  id: string; customerId: string; title: string; stage: Stage; qualification: string | null;
  followUp: string | null; revision: number;
};
export type Rating = { score: number; comment: string | null };
export type InternalRating = Rating & { id: string; occurredAt: string };
export type PortalRating = Rating & { orderId: string; companyId: string; submittedAt: string };
export type Results<T> = Page<T> & { count: number; stars: number };
export type Feedback = { internal: Results<InternalRating>; portal?: Results<PortalRating> };
export type Credit = {
  revision: number; enabled: boolean; available: boolean; canConfigure: boolean; provider: string | null;
  approval: string | null; basis: string | null; purpose: string | null; retentionDays: number | null;
};

export const date = (value: string) => value.split('-').reverse().join('.');
export const today = () => {
  const local = new Date();
  return [local.getFullYear(), String(local.getMonth() + 1).padStart(2, '0'), String(local.getDate()).padStart(2, '0')].join('-');
};
export const when = (value: string) => new Date(value).toLocaleString('de-DE', {
  dateStyle: 'medium', timeStyle: 'short'
});
export const portalCustomer = (id: string) => '/portal/customers/' + id;
export const pathFor = (id: string) => '/customers/' + id;
export const field = (form: FormData, name: string) => String(form.get(name) ?? '').trim();
export const names: Record<Stage, string> = {
  new: 'Neu', qualified: 'Qualifiziert', proposal: 'Angebotsphase', won: 'Gewonnen', lost: 'Verloren'
};

export const areas = {
  readHistory: 'Historie', readInternalTasks: 'Interne Aufgaben', readNotes: 'Notizen', readPrices: 'Konditionen',
  readPipeline: 'Pipeline', readFeedback: 'Bewertungen', checkCredit: 'Bonitätsprüfung'
};
export type Area = keyof typeof areas;
export const sections = Object.keys(areas) as Area[];
export type Workspace =
  | { area: 'readHistory'; first: Feed }
  | { area: 'readInternalTasks'; first: Page<InternalTask> }
  | { area: 'readNotes'; first: Page<Note> }
  | { area: 'readPrices'; first: Page<Group> }
  | { area: 'readPipeline'; first: Page<Lead> }
  | { area: 'readFeedback'; first: Feedback }
  | { area: 'checkCredit'; first: Credit };

export async function loadArea({ api, customer, rights, source }: SalesProps, area: Area): Promise<Workspace> {
  const path = pathFor(customer.id);
  switch (area) {
    case 'readHistory': return { area, first: await api<Feed>(path + '/activity') };
    case 'readInternalTasks': return { area, first: await source<Page<InternalTask>>('/communication' + path + '/tasks') };
    case 'readNotes': return { area, first: await api<Page<Note>>(path + '/notes') };
    case 'readPrices': return { area, first: await api<Page<Group>>('/groups') };
    case 'readPipeline': return { area, first: await api<Page<Lead>>('/leads?customerId=' + customer.id) };
    case 'checkCredit': return { area, first: await api<Credit>('/credit') };
    case 'readFeedback': return { area, first: {
      internal: await api<Results<InternalRating>>(path + '/ratings'),
      portal: rights.readOrders ? await source<Results<PortalRating>>(portalCustomer(customer.id) + '/ratings') : undefined
    } };
  }
}
