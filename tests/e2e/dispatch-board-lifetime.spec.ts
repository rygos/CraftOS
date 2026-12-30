import { expect, test } from '@playwright/test';

// Exercise the built TenantPage. Only static assets may reach the preview server.
const id = (n: number) => '11111111-1111-4111-8111-' + String(n).padStart(12, '0');
const tenantId = id(1), actorId = id(2), companyId = id(3), appointmentId = id(4), employeeId = id(5);
const branchId = id(6), customerId = id(7), projectId = id(8), taskId = id(9), teamId = id(10);
const packageId = id(11), orderId = id(12), siteId = id(13), userId = id(14);
const companies = [{ id: companyId, name: 'Testbetrieb' }];
const rights = { customers: true, board: true, projects: true, orders: true, resources: true };
const access = { dispatch: true, editDispatch: true, companies: [...companies, { id: id(90), name: 'Andere' }] };
const board = { branches: [{ id: branchId }], qualificationTypes: [], entries: [],
  people: [{ id: employeeId, active: true, name: 'Mira', number: '42', branchId, teamId, canEdit: true }] };
const entry = { id: appointmentId, employeeId, revision: 7, canEdit: true,
  plan: { employeeId, branchId, status: 'planned', private: false } };
const project = { id: projectId, companyId, customerId, customer: 'Testkunde', name: 'Werk',
  number: 'P-1', completed: false, archived: false };
const index = { items: [project], companies, projects: true, edit: true, orders: true, listingOrders: false, next: null };
const file = { project, partial: false, closed: false, siteId: null, revision: 8,
  rights: { orders: true, edit: true, properties: true }, sites: [{ id: siteId }], orders: [{ id: orderId, number: 'A-1' }],
  packages: [{ id: packageId, orderId, siteId, title: 'Ausbau', done: false }],
  schedule: { items: [{ task: { id: taskId, kind: 'task', title: 'Montage', packageId, done: false } }] } };
const head = { employeeId, userId, headRevision: 0, headState: 'none' };
const preview = { appointmentId, branchId, teamId, taskId, packageId, orderId, siteId, customerId, projectId,
  projectRevision: 8, allocationRevision: 7, candidates: [head, { ...head, employeeId: id(15), userId: id(16) }] };
const base = '/scheduling/companies/' + companyId + '/mobile-orders/appointments/' + appointmentId;
const url = base + '/dispatch-preview-v1?allocationRevision=7&customerId=' + customerId +
  '&projectId=' + projectId + '&projectRevision=8&taskId=' + taskId;

for (const change of ['logout', 'actor', 'tenant'] as const) {
  test('Unconfirmed dispatch across ' + change + ' outside the board after migration', async ({ page, baseURL }) => {
    const origin = new URL(baseURL!).origin;
    const errors: string[] = [];
    page.on('pageerror', e => errors.push(e.name));
    const tenant = { id: tenantId, name: 'Werkstatt', canManage: false, revision: 1, members: [] };
    const root = '/tenants/' + tenantId;
    const office = '/scheduling/companies/' + companyId;
    const button = (name: string) => page.getByRole('button', { name, exact: true });
    const other = { ...tenant, id: id(91), name: 'Zweigstelle' };
    const active = page.getByRole('combobox', { name: 'Aktiver Mandant' });
    let actor = actorId, expired = false, login = 0, posted = 0, previews = 0;
    let finish!: () => void;
    const hold = new Promise<void>(resolve => { finish = resolve; });
    await page.clock.install({ time: new Date('2031-02-03T06:00:00Z') });
    await page.route('**/*', async route => {
      const req = route.request(), u = new URL(req.url());
      const unexpected = () => { errors.push(req.method() + ' ' + u.pathname); return route.abort(); };
      if (u.origin !== origin) return unexpected();
      if (req.method() === 'GET' && /^\/(mandanten|assets\/[A-Za-z0-9_.-]+|craftos\.svg)$/.test(u.pathname))
        return route.continue();
      if (!u.pathname.startsWith('/api/v1/')) return unexpected();
      const path = u.pathname.slice('/api/v1'.length), q = Object.fromEntries(u.searchParams);
      const respond = (json: unknown, status = 200) =>
        route.fulfill({ status, json, headers: { 'cache-control': 'no-store' } });
      if (req.method() === 'POST') {
        if (path === '/auth/login') {
          if (req.postDataJSON().handle !== (actor === actorId ? 'office' : 'other')) return unexpected();
          login++;
          const t = await page.evaluate(() => Date.now());
          return respond({ access: 'synthetic-' + login, sessionId: id(60 + login),
            expiresAt: new Date(t + 60000).toISOString(), absoluteEnd: new Date(t + 360000).toISOString() });
        }
        if (path === root + office + '/resources/preview')
          return respond({ suggestions: [{ window: req.postDataJSON().first, weather: 'independent' }], excluded: [] });
        if (path === root + office + '/resources/book') {
          const body = req.postDataJSON();
          return respond({ ...entry, seriesId: body.requestId,
            startUtc: '2031-02-03T08:00:00Z', endUtc: '2031-02-03T09:00:00Z',
            plan: { ...entry.plan, ...body.window, zone: 'Europe/Berlin', title: body.title } });
        }
        if (path === root + base + '/employees/' + employeeId) {
          posted++;
          await hold;
          return respond({ revision: 1, withdrawn: false });
        }
        return unexpected();
      }
      if (req.method() === 'DELETE' && path === '/sessions/' + id(60 + login)) return route.fulfill({ status: 204 });
      if (req.method() !== 'GET') return unexpected();
      if (path === '/auth/providers') return respond([]);
      if (req.headers().authorization !== 'Bearer synthetic-' + login) return unexpected();
      if (path === '/tenants') return expired ? respond({}, 401) : respond({ userId: actor, tenantIds: [tenantId, other.id] });
      if (path === '/users/me') return respond({ account: { id: actor, handle: actor === actorId ? 'office' : 'other',
        displayName: 'Test', enabled: true, revision: 1 }, theme: 'light', density: 'standard', canManageUsers: false });
      if (path === '/tenants/choices') return respond({ items: [tenant, other], next: null });
      for (const item of [tenant, other]) {
        const prefix = '/tenants/' + item.id;
        if (path === prefix) return respond(item);
        if (path === prefix + '/workspace') return respond(rights);
        if (path === prefix + '/crm/customers/summary') return respond([]);
      }
      if (actor !== actorId) return unexpected();
      if (path === root + '/scheduling/access') return respond(access);
      if (path === root + '/scheduling/companies/' + id(90) + '/appointments') return respond({}, 500);
      if (path === root + office + '/appointments') return respond({ ...board, from: q.from, days: +q.days });
      if (path === root + office + '/resources') return respond({ ...board, teams: [{ id: teamId, name: 'Montage' }],
        resources: [], window: { ...q, minutes: +q.minutes } });
      if (path === root + '/projects/overview') return respond(index);
      if (path === root + '/projects/customers/' + customerId + '/projects/' + projectId + '/file') return respond(file);
      if (path + u.search === root + url) { previews++; return respond(preview); }
      return unexpected();
    });
    const company = page.getByRole('combobox', { name: 'Gesellschaft', exact: true });
    const warning = page.getByText('Änderung möglicherweise gespeichert. Vor erneutem Versuch den aktuellen Stand prüfen.',
      { exact: true });
    async function signin() {
      await page.getByLabel('Benutzername', { exact: true }).fill(actor === actorId ? 'office' : 'other');
      await page.getByLabel('Passwort', { exact: true }).fill('synthetic-local-office-only');
      await page.getByLabel('Gerätename', { exact: true }).fill('Test');
      await button('Anmelden').click();
      await button(tenant.name).click();
      await expect(active).toHaveValue(tenantId);
    }
    async function open() {
      await button('Plantafel').click();
      await company.selectOption(companyId);
      await expect(button('Einsatz planen')).toBeVisible();
    }
    async function reserve() {
      await button('Einsatz planen').click();
      await page.getByLabel('Einsatz', { exact: true }).fill('Montage');
      for (const [name, value] of [['Einsatzort', branchId], ['Team', teamId], ['Verantwortlich', employeeId]]) {
        await page.getByRole('combobox', { name, exact: true }).selectOption(value);
      }
      await button('Zeiten prüfen').click();
      await page.getByRole('button', { name: /^Auswählen ·/ }).click();
      await button('Einsatz buchen').click();
    }
    async function choose() {
      await expect(page.getByRole('group', {name: 'Eine gebuchte Person wählen'})).toBeVisible();
      const radio = page.getByRole('radio', {name: /Mira · 42/});
      await expect(radio).not.toBeChecked();
      await radio.press('Space');
    }

    async function expire() {
      expired = true;
      await page.clock.fastForward(61000);
      await expect(page.locator('#board-result')).toHaveCount(0);
      await expect(warning).toHaveCount(0);
      await button('Sicherheit').click();
      await button('Mandanten').click();
      await expect(button('Anmelden')).toBeVisible();
      expired = false;
    }

    await page.goto('/mandanten');
    await signin();
    await open();
    await reserve();
    await button('Zuordnung prüfen').click();
    await button('Testkunde · P-1 · Werk').click();
    await button('A-1 · Ausbau · Montage').click();
    await choose();
    await button('Freigeben').click();
    await expect.poll(() => posted).toBe(1);

    if (change === 'tenant') {
      await button('Zur Plantafel').click();
      await expect(warning).toBeVisible();
      await active.selectOption(other.id);
      await expect(active).toHaveValue(other.id);
      await expect(warning).toHaveCount(0);
      await active.selectOption(tenantId);
      await expect(active).toHaveValue(tenantId);
      finish();
    } else {
      await expire();
      if (change === 'actor') {
        actor = id(92);
        await signin();
        await expect(warning).toHaveCount(0);
        await expire(); // no explicit logout and no intervening board
        actor = actorId;
      }
      await signin();
      if (change === 'logout') {
        await open();
        await expect(warning).toBeVisible();
        await expect(page.getByRole('radio')).toHaveCount(0);
        finish();
        await button('Sicherheit').click();
        await open();
        await expect(warning).toBeVisible();
        const failed = page.waitForResponse(r => r.url().includes(id(90) + '/appointments?'));
        await company.selectOption({ label: 'Andere' });
        expect((await failed).status()).toBe(500);
        await expect(page.getByText('Verbindung unterbrochen. Versuchen Sie es erneut.', { exact: true })).toBeVisible();
        await expect(warning).toBeVisible();
        await expect(company).toHaveValue(companyId);
        await button('Abmelden').click();
        await signin();
      } else finish();
    }
    await open();
    await expect(warning).toHaveCount(0);
    expect(posted).toBe(1);
    expect(previews).toBe(2);
    expect(errors).toEqual([]);
  });
}
