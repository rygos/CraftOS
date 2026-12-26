import type { InspectionLog } from './inspections';
import type { Schedule } from './schedule';
import type { CatalogControls } from './catalog';
import type { Company } from './sales';

export type RegisterItem = {
  id: string; companyId: string; customerId: string; customer: string; archived: boolean; number: string;
  name: string; createdAt: string; completed: boolean; fromQuote: boolean; canInspect: boolean; canReadContract: boolean;
};
export type ProjectIndex = {
  items: RegisterItem[]; next: string | null; companies: Company[]; projects: boolean; orders: boolean;
  edit: boolean; editOrders: boolean; manageNumbers: boolean; share: boolean; listingOrders: boolean;
  manageProjectNumbers: boolean;
};
export type Person = { userId: string; name: string };
export type SubOrder = { id: string; number: string; title: string; responsible: Person };
export type Site = {
  id: string; number: string; name: string; propertyRevision: number; restricted: boolean; readers: string[] | null;
};
export type WorkPackage = {
  id: string; title: string; orderId: string | null; siteId: string; trade: string; responsible: Person;
  start: string; end: string; done: boolean;
};
export const units = { time: 'Std.', material: '', cost: 'EUR' };
export const metrics = { time: 'Zeit', material: 'Material', cost: 'Kosten' };
export type Metric = keyof typeof metrics;
export type Value = {
  purchase?: { purchaseNumber: string; position: number; invoice: string; invoiceLine: string; orderNumber: string; deliveryNotes: string[] };
  id: string; packageId: string; stage: 'plan' | 'actual'; metric: Metric; material: string | null; unit: string;
  amount: string; source: string; calculationId: string | null; serviceId: string | null; recordedBy: string;
  recordedAt: string; approvedBy: string | null; approvedAt: string | null; correction: string | null;
};
export const serviceStates = {
  requested: 'Angefragt', awarded: 'Beauftragt', completed: 'Erbracht', cancelled: 'Storniert'
};
export type Service = {
  id: string; packageId: string; supplierId: string; supplier: string; scope: string; agreedNet: string;
  status: keyof typeof serviceStates; award: string | null; invoice: string | null; changedAt: string;
};
export type Measure = {
  metric: Metric; material: string | null; unit: string; planned: string | null; actual: string | null;
  difference: string | null; pending: number; sources: string[];
};
export type Results = { totals: Measure[]; packages: { packageId: string; measures: Measure[] }[] };
export type Closure = {
  revision: number; dataRevision: number; actorId: string; occurredAt: string; note: string; report: Results;
};
export type ProjectFile = {
  project: { id: string; customerId: string; companyId: string; name: string; number: string };
  revision: number; leader: Person | null; orders: SubOrder[]; sites: Site[]; packages: WorkPackage[];
  values: Value[]; services: Service[]; analysis: Results; closed: boolean; closure: Closure | null;
  siteId: string | null; partial: boolean; schedule: Schedule; inspections?: InspectionLog;
  rights: { edit: boolean; orders: boolean; properties: boolean; time: boolean; costs: boolean;
    values: boolean; approve: boolean; services: boolean; close: boolean; deadlines: boolean; reviewDeadlines: boolean };
};
export type ProjectControls = CatalogControls & { actor: string; documents: boolean; calculations: boolean };
export type FileControls = ProjectControls & {
  record: ProjectFile; path: string; archived: boolean;
  change: (data: object, message: string, done?: () => void) => void;
};

export const projectPath = (customer: string) => '/projects/customers/' + customer + '/projects';
export const orderPath = (customer: string) => '/projects/customers/' + customer + '/orders';
export const orderGrantPath = (customer: string, order: string) =>
  '/portal/customers/' + customer + '/orders/' + order + '/grants';
export { decimal } from './prices';
export const measureName = (row: Measure | Value) => row.material || metrics[row.metric];
export function amount(row: Measure | Value, value: string | null) {
  if (value === null) return 'Offen';
  const [whole, fraction] = value.split('.');
  const digits = whole.replace(/\B(?=(\d{3})+(?!\d))/g, '.');
  return digits + (fraction ? ',' + fraction : '') + ' ' + (units[row.metric] || row.unit);
}
export type OrderTimeGroup = {
  order: SubOrder;
  rows: { work: WorkPackage; time: Measure; sources: Value[] }[];
};
export function orderTimes({ rights, orders, packages, analysis, values }: ProjectFile) {
  if (!rights.orders || !rights.time) return [];
  const times = new Map(analysis.packages.map(p => [p.packageId, p.measures.find(m => m.metric === 'time')]));
  const sources = new Map(values.filter(v => v.metric === 'time').map(v => [v.id, v]));
  const groups = new Map<string, OrderTimeGroup>(orders.map(order => [order.id, { order, rows: [] }]));
  for (const work of packages) {
    const group = work.orderId && groups.get(work.orderId);
    const time = times.get(work.id);
    if (!group || !time) continue;
    const linked = time.sources.map(id => sources.get(id)).filter((v): v is Value => v?.packageId === work.id);
    group.rows.push({ work, time, sources: linked });
  }
  return [...groups.values()].filter(group => group.rows.length);
}

export const actorLabel = (people: Person[], member: Person) => people.some(p =>
  p.userId !== member.userId && p.name === member.name) ? member.name + ' · ' + member.userId.slice(-8) : member.name;

export function missing(record: ProjectFile) {
  const hints: string[] = [];
  if (!record.leader) hints.push('Projektleitung bestimmen');
  if (!record.packages.length) hints.push('Mindestens ein Arbeitspaket einplanen');
  if (record.orders.some(order => !record.packages.some(p => p.orderId === order.id))) {
    hints.push('Jedem Teilauftrag ein Arbeitspaket zuordnen');
  }
  if (record.packages.some(p => !p.done)) hints.push('Alle Arbeitspakete als erledigt markieren');
  if (record.schedule.items.some(row => !row.task.done)) hints.push('Offene Vorgänge im Terminplan abschließen');
  if (record.schedule.deadlines.some(d => d.status === 'pending')) hints.push('Offene Friständerungen prüfen');
  if (record.services.some(s => s.status === 'requested' || s.status === 'awarded')) {
    hints.push('Offene Fremdleistungen abschließen oder stornieren');
  }
  if (record.analysis.totals.some(t => t.planned === null || (t.actual === null && !t.pending))) {
    hints.push('Soll und Ist je Arbeitspaket, Material und Einheit vervollständigen');
  }
  if (record.analysis.totals.some(t => t.pending)) hints.push('Ist-Werte durch eine zweite Person freigeben lassen');
  return hints;
}

export function timeline(packages: WorkPackage[]) {
  if (!packages.length) return null;
  const day = (date: string) => Date.parse(date + 'T00:00:00Z') / 86400000;
  const start = Math.min(...packages.map(p => day(p.start)));
  const end = Math.max(...packages.map(p => day(p.end)));
  const span = end - start + 1;
  return { start, end, bars: packages.map(p => ({
    row: p, left: (day(p.start) - start) * 100 / span, width: (day(p.end) + 1 - day(p.start)) * 100 / span
  })) };
}
