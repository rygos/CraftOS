import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, type APIRequestContext, type Page } from '@playwright/test';

// Isolated migrated Host only. The development account prepares data, never dispatches.
export async function dispatchFixture(request: APIRequestContext) {
  const owner = readFileSync(join(process.env.CRAFTOS_E2E_ACCOUNTS!, 'a'), 'utf8').trim();
  async function call(path: string, body?: object, method = body ? 'POST' : 'GET', bearer = owner) {
    const response = await request.fetch('/api/v1' + path, {
      method, data: body, maxRedirects: 0, headers: { 'Content-Type': 'application/json',
        ...(bearer ? { Authorization: 'Bearer ' + bearer } : {}) }
    }).catch(() => { throw new Error('Synthetic fixture transport failed'); });
    expect([200, 201], method + ' ' + path).toContain(response.status());
    expect(response.headers()['cache-control']).toBe('no-store');
    return response.json();
  }

  const name = 'Zuordnung · Teamfreigabe';
  const ownerId = (await call('/tenants')).userId;
  const tenant = (await call('/tenants', { requestId: randomUUID(), name })).id;
  const root = '/tenants/' + tenant;
  const companies = root + '/organization/companies';
  const companyId = (await call(companies, {
    revision: 1, name: 'Elbe Montage', legalForm: 'GmbH', seat: 'Hamburg'
  })).selected.id;
  const company = companies + '/' + companyId;
  const branchId = (await call(company + '/branches', {
    revision: 2, code: 'HH', name: 'Hamburg'
  })).selected.branches[0].id;
  const departmentId = (await call(company + '/departments', {
    revision: 3, name: 'Montage', branchId
  })).selected.departments[0].id;
  const teamId = (await call(company + '/teams', {
    revision: 4, name: 'Team Elbe', departmentId
  })).selected.teams[0].id;
  const permissions = root + '/permissions';
  const project = ['crm.customers.read', 'crm.properties.read', 'projects.directory.read', 'projects.orders.read'];
  const planning = [...project, 'projects.directory.edit', 'scheduling.dispatch.read', 'scheduling.dispatch.edit',
    'scheduling.resources.read', 'scheduling.resources.book', 'scheduling.qualifications.select'];
  const mobile = root + '/scheduling/companies/' + companyId + '/mobile-orders';

  async function enroll(number: string, dispatcher: boolean) {
    const handle = 'team.' + randomUUID().slice(0, 12).replace('-', '');
    const displayName = 'Test ' + number;
    const userId = (await call('/users', { handle, displayName })).id;
    await call(root + '/members/' + userId + '?revision=' + (await call(root)).revision, undefined, 'PUT');
    await call(company + '/members/' + userId, { revision: (await call(company)).revision }, 'PUT');
    async function allow(allow: string[]) {
      const { revision, members } = await call(permissions);
      const { membershipId } = members.find((m: { userId: string }) => m.userId === userId);
      await call(permissions + '/members/' + userId, { membershipId, revision, allow, roleIds: [], deny: [] }, 'PUT');
      return membershipId;
    }
    const membershipId = await allow(dispatcher ? [...planning, 'scheduling.mobile.assign']
      : [...project, 'scheduling.personal.read', 'scheduling.mobile.read']);
    const employeeId = (await call(root + '/personnel/companies/' + companyId + '/employees', {
      number, details: { name: displayName, job: 'Montage', active: true, branchId,
        teamId: dispatcher ? null : teamId, membershipId, changeAccount: true }
    })).id;
    const { code } = await call('/users/' + userId + '/activation', {});
    const password = randomUUID();
    let access = '';
    async function signIn(page: Page) {
      const button = (name: string) => page.getByRole('button', { name, exact: true });
      await page.goto('/mandanten');
      await button('Konto aktivieren').click();
      await page.getByLabel('Aktivierungscode', { exact: true }).fill(code);
      await page.getByLabel('Neues Passwort', { exact: true }).fill(password);
      await page.getByLabel('Gerätename', { exact: true }).fill('Testbüro');
      await button('Aktivieren und anmelden').click();
      await expect(page.getByTestId('account-id')).toHaveText(userId);
      await button(name).click();
    }
    if (!dispatcher) {
      access = (await call('/auth/activate', { code, password, device: displayName }, 'POST', '')).access;
      if (!access) throw new Error('Missing personal access');
    }
    return { userId, employeeId, signIn, own: () => call(mobile, undefined, 'GET', access), revoke: () => allow(planning) };
  }
  const a = await enroll('MA-01', false);
  const b = await enroll('MB-02', false);
  const office = await enroll('BU-03', true);
  const customers = root + '/crm/customers';
  const customerId = (await call(customers, { requestId: randomUUID(),
    customer: { number: 'K-486', kind: 'business', name: 'Test Elbe' } })).customer.id;
  const home = root + '/projects/customers/' + customerId;
  const projectId = (await call(home + '/projects', { companyId, number: 'P-486', name: 'Werk' })).id;
  const siteId = (await call(customers + '/' + customerId + '/properties', { number: '01', name: 'Halle' })).property.id;
  const orderId = (await call(home + '/orders', { companyId, number: 'A-486', title: 'Montage' })).id;
  const file = home + '/projects/' + projectId + '/file';
  let state = await call(file);
  async function change(data: object) { state = await call(file, { revision: state.revision, ...data }); }
  await change({ phase: { title: 'Montage' } });
  await change({ order: { orderId, responsibleId: ownerId } });
  await change({ site: { propertyId: siteId, readers: [] } });
  await change({ package: { title: 'Ausbau', trade: 'Bau', orderId, siteId, responsibleId: ownerId,
    start: '2031-01-01', end: '2031-04-30', done: false } });
  const packageId = state.packages[0].id;
  await change({ task: { kind: 'task', title: 'Einbau', phaseId: state.schedule.phases[0].id,
    packageId, responsibleId: a.userId, earliest: '2031-02-01', days: 1, predecessors: [], steps: [], done: false } });
  return { a, b, signIn: office.signIn, revoke: office.revoke, branchId, mobile: '/api/v1' + mobile,
    refs: { teamId, customerId, projectId, projectRevision: state.revision,
      taskId: state.schedule.items[0].task.id, packageId, orderId, siteId } };
}
