import type { BoardAccess, BoardPage } from './board';
import type { CalendarEntry } from './calendar';
import { projectPath, type ProjectFile, type ProjectIndex, type RegisterItem } from './projects';
import type { WorkRequest } from './resources';
import type { Access } from './workspace';

export type DispatchContext = {
  tenantId: string; actorId: string; companyId: string; owner: boolean;
  rights: Pick<Access, 'board' | 'resources' | 'customers' | 'projects' | 'orders'>;
  access: BoardAccess; page: BoardPage;
  outcome: { kind: 'booked'; entry: CalendarEntry; work: WorkRequest };
};
export type Booking = { appointmentId: string; allocationRevision: number; branchId: string; lead: string; teamId: string | null };
export type Project = Pick<RegisterItem, 'customerId' | 'customer' | 'id' | 'name' | 'number'>;
export type Choice = {
  projectRevision: number; taskId: string; packageId: string; orderId: string; siteId: string; label: string;
};
export type Candidate = {
  employeeId: string; userId: string; headRevision: number;
  headState: 'none' | 'withdrawn' | 'current' | 'replacement-required';
};
export type Preview = { teamId: string | null; candidates: Candidate[] };

const uuid = (v: unknown): v is string => typeof v === 'string' && v !== '00000000-0000-0000-0000-000000000000'
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/.test(v);
const positive = (v: unknown): v is number => typeof v === 'number' && Number.isSafeInteger(v) && v > 0;
const text = (v: unknown): v is string => typeof v === 'string' && !!v.trim();
function check(ok: unknown): asserts ok {
  if (!ok) throw new Error('Ungültiger Zuordnungsstand');
}
function exact(value: unknown, keys: string[]): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value) &&
    Object.keys(value).length === keys.length && keys.every(k => Object.hasOwn(value, k));
}

export function booked(ctx: DispatchContext): Booking | null {
  const { companyId, tenantId, actorId, owner, rights, access, page, outcome } = ctx;
  const { id, revision, employeeId, plan, canEdit } = outcome.entry;
  const { work } = outcome;
  if (outcome.kind !== 'booked' || owner !== false || ![companyId, tenantId, actorId].every(uuid) ||
      ![rights.board, rights.resources, rights.customers, rights.projects, rights.orders,
        access.dispatch, access.editDispatch, canEdit].every(flag => flag === true) ||
      !access.companies.some(c => c.id === companyId) || !Array.isArray(page.qualificationTypes) ||
      !uuid(id) || !positive(revision) || !uuid(employeeId) || plan?.employeeId !== employeeId ||
      !uuid(plan.branchId) || plan.branchId !== work.branchId || employeeId !== work.employeeId ||
      !page.branches.some(b => b.id === plan.branchId) ||
      (work.requirements.teamId !== null && !uuid(work.requirements.teamId)) ||
      plan.private !== false || !['planned', 'confirmed'].includes(plan.status)) return null;
  return { appointmentId: id, allocationRevision: revision, branchId: plan.branchId, lead: employeeId, teamId: work.requirements.teamId };
}

export function directoryPath(company: string, after?: string) {
  check(uuid(company) && (after === undefined || uuid(after)));
  return '/projects/overview?orders=false&companyId=' + company + (after ? '&after=' + after : '');
}

export function directory(data: ProjectIndex, company: string, after?: string) {
  check(data.projects === true && data.orders === true && data.edit === true && data.listingOrders === false &&
    data.companies.some(c => c.id === company) && data.items.length <= 25 &&
    (data.next === null || (uuid(data.next) && data.next !== after && data.items.at(-1)?.id === data.next)));
  const seen = new Set<string>();
  const items: Project[] = [];
  for (const row of data.items) {
    check(row.companyId === company && uuid(row.id) && uuid(row.customerId) && !seen.has(row.id));
    seen.add(row.id);
    if (row.completed !== false || row.archived !== false) continue;
    const { customerId, customer, id, name, number } = row;
    check([customer, name, number].every(text));
    items.push({ customerId, customer, id, name, number });
  }
  return { items, next: data.next };
}

export const filePath = (p: Project) => projectPath(p.customerId) + '/' + p.id + '/file';

export function choices(data: ProjectFile, company: string, p: Project): Choice[] {
  check(data.project.id === p.id && data.project.customerId === p.customerId && data.project.companyId === company &&
    data.closed === false && data.partial === false && data.siteId === null && positive(data.revision) &&
    data.rights.edit === true && data.rights.orders === true && data.rights.properties === true);
  const result: Choice[] = [];
  const tasks = new Set<string>();
  for (const { task } of data.schedule.items) {
    if (task.kind !== 'task' || task.done !== false) continue;
    check(uuid(task.id) && !tasks.has(task.id) && uuid(task.packageId));
    tasks.add(task.id);
    const matches = data.packages.filter(w => w.id === task.packageId);
    check(matches.length === 1);
    const work = matches[0];
    if (work.done !== false || work.orderId === null) continue;
    const orders = data.orders.filter(o => o.id === work.orderId);
    check(uuid(work.orderId) && uuid(work.siteId) && orders.length === 1 &&
      data.sites.filter(s => s.id === work.siteId).length === 1 && [orders[0].number, work.title, task.title].every(text));
    result.push({ projectRevision: data.revision, taskId: task.id, packageId: work.id,
      orderId: work.orderId, siteId: work.siteId, label: [orders[0].number, work.title, task.title].join(' · ') });
  }
  const labels = new Set<string>(), repeated = new Set<string>();
  for (const { label } of result) {
    if (labels.has(label)) repeated.add(label);
    labels.add(label);
  }
  return result.map(t => repeated.has(t.label) ? { ...t, label: t.label + ' · ' + t.taskId } : t);
}

export const appointmentPath = (company: string, b: Booking) =>
  '/scheduling/companies/' + company + '/mobile-orders/appointments/' + b.appointmentId;

export function previewPath(company: string, b: Booking, p: Project, task: Choice) {
  return appointmentPath(company, b) + '/dispatch-preview-v1?allocationRevision=' + b.allocationRevision +
    '&customerId=' + p.customerId + '&projectId=' + p.id + '&projectRevision=' + task.projectRevision +
    '&taskId=' + task.taskId;
}

export function verified(data: unknown, b: Booking, p: Project, task: Choice): Preview {
  const { taskId, packageId, orderId, siteId, projectRevision } = task;
  const expected = { appointmentId: b.appointmentId, allocationRevision: b.allocationRevision,
    branchId: b.branchId, customerId: p.customerId, projectId: p.id, projectRevision, taskId, packageId, orderId, siteId };
  check(exact(data, [...Object.keys(expected), 'teamId', 'candidates']));
  for (const [k, v] of Object.entries(expected)) check(data[k] === v);
  const { teamId, candidates } = data;
  check(teamId === b.teamId && (teamId === null || uuid(teamId)) && Array.isArray(candidates) && candidates.length <= 50);
  const people = new Set<string>(), accounts = new Set<string>();
  return { teamId, candidates: candidates.map((row): Candidate => {
    check(exact(row, ['employeeId', 'userId', 'headRevision', 'headState']));
    const { employeeId, userId, headRevision, headState } = row;
    check(uuid(employeeId) && uuid(userId) && !people.has(employeeId) && !accounts.has(userId) &&
      (teamId !== null || employeeId === b.lead));
    check((headState === 'none' && headRevision === 0) ||
      ((headState === 'current' || headState === 'replacement-required' || headState === 'withdrawn') &&
        positive(headRevision) && headRevision < Number.MAX_SAFE_INTEGER));
    people.add(employeeId);
    accounts.add(userId);
    return { employeeId, userId, headRevision, headState };
  }) };
}

export function employeeLabel(page: BoardPage, b: Booking, candidate: Candidate) {
  const matches = page.people.filter(person => person.id === candidate.employeeId);
  const person = matches[0];
  return matches.length === 1 && person.active === true && person.branchId === b.branchId &&
    text(person.name) && text(person.number) ? person.name + ' · ' + person.number : 'Personal-ID ' + candidate.employeeId;
}

export function command(company: string, b: Booking, p: Project, task: Choice, preview: Preview, person: Candidate) {
  check(preview.teamId === b.teamId && preview.candidates.includes(person));
  const withdraw = person.headState === 'current';
  const { projectRevision, taskId, packageId, orderId, siteId } = task;
  return { path: appointmentPath(company, b) + '/employees/' + person.employeeId,
    body: { requestId: crypto.randomUUID(), revision: person.headRevision, branchId: b.branchId, withdraw,
      link: withdraw ? null : { allocationRevision: b.allocationRevision, teamId: preview.teamId,
        userId: person.userId, customerId: p.customerId, projectId: p.id, projectRevision, taskId, packageId, orderId, siteId } } };
}

export function checkReceipt(data: unknown, sent: { revision: number; withdraw: boolean }) {
  check(exact(data, ['revision', 'withdrawn']) && data.revision === sent.revision + 1 && data.withdrawn === sent.withdraw);
}
