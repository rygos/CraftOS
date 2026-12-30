import { expect, test } from 'vitest';
import type { ProjectFile, ProjectIndex } from './projects';
import { booked, choices, command, checkReceipt, directory, directoryPath, employeeLabel, filePath,
  previewPath, verified, type DispatchContext } from './dispatchSelection';

const id = (n: number) => '11111111-1111-4111-8111-' + String(n).padStart(12, '0');
const company = id(1), lead = id(2), branch = id(3);
const context: DispatchContext = {
  actorId: id(4), tenantId: id(5), companyId: company, owner: false,
  rights: { customers: true, board: true, orders: true, projects: true, resources: true },
  access: { dispatch: true, editDispatch: true, companies: [{ id: company, name: "Beispiel" }], company: false,
    personal: false, editPersonal: false, editCompany: false, notify: false },
  page: { from: '2031-01-01', days: 1, entries: [], branches: [{ id: branch, name: 'Nord' }], qualificationTypes: [], people: [{ id: lead, name: 'Mira', number: '42', branchId: branch, active: true, self: false, canEdit: true }] },
  outcome: { kind: 'booked', work: { employeeId: lead, branchId: branch, requirements: {
    teamId: null, items: [], requiredJob: null, weather: null } }, entry: { id: id(6), employeeId: lead, canEdit: true, revision: 7,
    startUtc: '2031-01-01T09:00:00Z', endUtc: '2031-01-01T10:00:00Z', seriesId: id(33),
    count: 1, everyWeeks: 1, originalDay: '2031-01-01', position: 1, customerEvent: false, receipt: null,
    plan: { title: 'Test', day: '2031-01-01', at: '10:00', minutes: 60, zone: 'Europe/Berlin', channel: null,
      branchId: branch, employeeId: lead, private: false, status: 'confirmed' } } }
};
const booking = booked(context)!;
const project = { id: id(7), name: 'Werk', customer: 'Beispiel', customerId: id(8), number: 'P-1' };
const task = { taskId: id(9), orderId: id(10), packageId: id(11), siteId: id(12), projectRevision: 8 };
const file = {
  project: { ...project, companyId: company }, revision: 8, partial: false, closed: false, siteId: null,
  rights: { edit: true, orders: true, properties: true },
  orders: [{ id: task.orderId, number: 'A-10' }], sites: [{ id: task.siteId }],
  packages: [{ id: task.packageId, title: 'Paket', orderId: task.orderId, siteId: task.siteId, done: false }],
  schedule: { items: [{ task: { id: task.taskId, packageId: task.packageId, done: false, title: 'Prüfen', kind: 'task' } }] }
} as unknown as ProjectFile;
const [choice] = choices(file, company, project);
const person = { employeeId: lead, userId: id(13), headState: 'none', headRevision: 0 };
const response = { appointmentId: id(6), allocationRevision: 7, branchId: branch, teamId: null,
  customerId: project.customerId, projectId: project.id, ...task, candidates: [person] };
const read = (patch: object = {}) => verified({ ...response, ...patch }, booking, project, choice);

test('only an explicit visible booked result with a positive observed revision qualifies', () => {
  expect(booking).toEqual({ appointmentId: id(6), allocationRevision: 7, branchId: branch, lead, teamId: null });
  expect(booked({ ...context, owner: true })).toBeNull();
  expect(booked({ ...context, outcome: { ...context.outcome, kind: 'saved' as 'booked' } })).toBeNull();
  for (const key of Object.keys(context.rights)) {
    expect(booked({ ...context, rights: { ...context.rights, [key]: false } })).toBeNull();
  }
  const { entry, work } = context.outcome;
  for (const patch of [{ employeeId: id(99) }, { branchId: id(99) }, { branchId: null }]) {
    expect(booked({ ...context, outcome: { ...context.outcome, work: { ...work, ...patch } } })).toBeNull();
  }
  expect(booked({ ...context, page: { ...context.page, branches: [] } })).toBeNull();
  for (const patch of [{ id: null }, { revision: null }, { revision: 0 }, { revision: 2 ** 53 }, { canEdit: false },
    { plan: null }, { plan: { ...entry.plan, private: true } }, { plan: { ...entry.plan, branchId: null } },
    { plan: { ...entry.plan, status: 'cancelled' } }, { employeeId: id(14) }]) {
    expect(booked({ ...context, outcome: { ...context.outcome, entry: { ...entry, ...patch } as typeof entry } })).toBeNull();
  }
});

test('existing company project, full visible file and open task bind every reference', () => {
  const row = { ...project, companyId: company, archived: false, completed: false };
  const index = { items: [row], companies: [{ id: company }], listingOrders: false, projects: true,
    orders: true, edit: true, next: null } as unknown as ProjectIndex;
  expect(directoryPath(company)).toBe('/projects/overview?orders=false&companyId=' + company);
  expect(directory(index, company).items).toEqual([project]);
  expect(() => directory(index, id(88))).toThrow();
  expect(() => directory({ ...index, edit: false }, company)).toThrow();
  expect(filePath(project)).toBe('/projects/customers/' + id(8) + '/projects/' + id(7) + '/file');
  expect(choice).toEqual({ ...task, label: 'A-10 · Paket · Prüfen' });
  for (const patch of [{ partial: true }, { closed: true }, { revision: 0 }, { orders: [] }, { sites: [] },
    { packages: [] }, { project: { ...file.project, customerId: id(77) } }, { rights: { ...file.rights, edit: false } }]) {
    expect(() => choices({ ...file, ...patch }, company, project)).toThrow();
  }
  expect(choices({ ...file, packages: [{ ...file.packages[0], done: true }] }, company, project)).toEqual([]);
  expect(previewPath(company, booking, project, choice)).toBe('/scheduling/companies/' + company +
    '/mobile-orders/appointments/' + id(6) + '/dispatch-preview-v1?allocationRevision=7&customerId=' + id(8) +
    '&projectId=' + id(7) + '&projectRevision=8&taskId=' + id(9));
});

test('reject stale, malformed, overbroad, ambiguous or unbound previews', () => {
  for (const field of Object.keys(response)) expect(() => read({ [field]: 'wrong' })).toThrow();
  for (const patch of [{ actorId: id(22) }, { projectRevision: 7 }, { branchId: id(14) }, { allocationRevision: 6 },
    { teamId: id(22) }, { candidates: Array(51).fill(person) }, { candidates: [person, person] }]) {
    expect(() => read(patch)).toThrow();
  }
  for (const patch of [{ employeeId: id(33) }, { userId: null }, { headState: 'current' },
    { headRevision: 1 }, { headState: 'current', headRevision: 2 ** 53 }, { membershipId: id(7) }]) {
    expect(() => read({ candidates: [{ ...person, ...patch }] })).toThrow();
  }
  expect(read({ candidates: [] }).candidates).toEqual([]);
});

test('only a selected returned person and an exact receipt can complete one command', () => {
  const result = read();
  const selected = result.candidates[0];
  expect(employeeLabel(context.page, booking, selected)).toBe('Mira · 42');
  expect(employeeLabel({ ...context.page, people: [] }, booking, selected)).toBe('Personal-ID ' + lead);
  const send = () => command(company, booking, project, choice, result, selected);
  expect(() => command(company, booking, project, choice, result, { ...selected })).toThrow();
  const first = send();
  expect(first.body.requestId).not.toBe(send().body.requestId);
  expect(first.body).toEqual({ requestId: expect.any(String), revision: 0, branchId: branch, withdraw: false,
    link: { allocationRevision: 7, teamId: null, userId: person.userId, customerId: project.customerId,
      projectId: project.id, ...task } });
  expect(() => checkReceipt({ revision: 2, withdrawn: false }, first.body)).toThrow();
  expect(() => checkReceipt({ revision: 1, withdrawn: true }, first.body)).toThrow();
  checkReceipt({ revision: 1, withdrawn: false }, first.body);
  for (const headState of ['withdrawn', 'current', 'replacement-required']) {
    const team = { ...booking, teamId: id(20) };
    const fresh = verified({ ...response, teamId: team.teamId,
      candidates: [{ ...person, headState, headRevision: 9 }] }, team, project, choice);
    expect(() => command(company, booking, project, choice, fresh, fresh.candidates[0])).toThrow();
    const { body } = command(company, team, project, choice, fresh, fresh.candidates[0]);
    expect(body.revision).toBe(9);
    expect(body.withdraw).toBe(headState === 'current');
    expect(body.link === null).toBe(body.withdraw);
    if (!body.withdraw) expect(body.link?.teamId).toBe(id(20));
  }
});
