import type { CustomerKind } from './customers';
import type { QuoteRow } from './quotes';
import type { TemplateCompany } from './templates';

export type Account = { userId: string; tenantIds: string[] };
export type Tenant = {
  id: string; name: string; revision: number; canManage: boolean; members: string[];
  canRename: boolean; canEditGroups: boolean;
  memberIdentities?: { id: string; displayName: string; handle: string }[];
};
export type Access = {
  customers: boolean; pipeline: boolean; catalog: boolean; documents: boolean;
  staff: boolean; ownTimes: boolean; payrollPeriods: boolean; projectPeriods: boolean; calendar: boolean; board: boolean; resources: boolean; stock: boolean; purchases: boolean; suppliers: boolean; invoices: boolean; templates: boolean; costs: boolean; quotes: boolean; projects: boolean; orders: boolean; costSources: boolean;
};
export type Choices = { items: { id: string; name: string }[]; next: string | null };
export type Destination = 'dashboard' | 'customers' | 'quotes' | 'invoices' | 'suppliers' | 'purchases' | 'staff' | 'ownTimes' | 'periodInbox' | 'calendar' | 'board' | 'resources' | 'stock' | 'warehouses' | 'projects' | 'costs' | 'catalog' | 'documents'
  | 'templates' | 'search' | 'transfer' | 'organization' | 'wizard' | 'tenants' | 'privacy'
  | 'security' | 'portal' | 'profile';
export type Jump =
  | { area: 'warehouses'; company: string; warehouse: string }
  | { area: 'quotes'; company: TemplateCompany; quote?: QuoteRow }
  | { area: 'customers'; customerId?: string; kind?: CustomerKind };

export const titles: Record<Destination, string> = {
  dashboard: 'Übersicht', customers: 'Kundenstamm', costs: 'Kalkulation', quotes: 'Angebote', invoices: 'Rechnungen', projects: 'Projekte und Aufträge',
  suppliers: 'Lieferanten', purchases: 'Bestellungen', staff: 'Mitarbeitende', ownTimes: 'Eigene Zeiten', periodInbox: 'Monatszeiten übernehmen', calendar: 'Kalender', board: 'Plantafel', resources: 'Ressourcen', stock: 'Bedarfsermittlung', warehouses: 'Lager', catalog: 'Artikelstamm', documents: 'Dokumentablage', templates: 'Dokumentvorlagen',
  search: 'Globale Suche', transfer: 'Datenaustausch', organization: 'Unternehmensstruktur',
  wizard: 'Einrichtungsassistent', tenants: 'Mandantenverwaltung', privacy: 'Meine Daten',
  profile: 'Mein Profil', security: 'Sicherheit', portal: 'Kundenportal',
};

export function initials(name: string) {
  const words = name.trim().split(/\s+/);
  return ((words[0]?.[0] ?? '') + (words.length > 1 ? words.at(-1)?.[0] ?? '' : '')).toLocaleUpperCase('de');
}

export function choiceName(list: Choices['items'], item: Choices['items'][number]) {
  const duplicate = list.some(other => other.name === item.name && other.id !== item.id);
  return duplicate ? item.name + ' · ' + item.id.slice(-8) : item.name;
}
