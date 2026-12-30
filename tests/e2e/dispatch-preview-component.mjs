// Standalone synthetic browser test of the dialog and its board lifecycle. No app route or server.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { chromium, expect } from '@playwright/test';

const root = fileURLToPath(new URL('../../apps/web/', import.meta.url));
const { build } = await import(createRequire(root + 'package.json').resolve('vite'));
const entry = root + 'dispatch-component.jsx';
const output = await build({ root, logLevel: 'error', build: {
  write: false, cssCodeSplit: false, rolldownOptions: { input: entry, output: { format: 'iife' } }
}, plugins: [{
  name: 'isolated-dispatch-test',
  resolveId: id => id === entry ? entry : undefined,
  load: id => id !== entry ? undefined : `
    import { createRoot } from 'react-dom/client';
    import { BookedDispatch } from './src/BookedDispatch';
    import { BoardPanel } from './src/BoardPanel';
    import { BoardSessions } from './src/boardSession';
    import { boardUrl } from './src/board';
    import './src/style.css';
    import './src/workspaces.css';
    const controller = new AbortController();
    const {context} = window;
    const session = {
      tenantId: context.tenantId, actorId: context.actorId, companyId: context.companyId,
      generation: 1, signal: controller.signal, current: () => !controller.signal.aborted,
      expiresAt: Date.now() + 60000,
      api: async (path, method, data, signal, sent) => {
        signal.addEventListener('abort', () => window.aborted = true, { once: true });
        const pending = window.mock(path, method, data);
        if (method === 'POST') sent?.();
        const result = await pending;
        if (typeof result === 'number') throw result;
        return result;
      }
    };
    window.revoke = () => controller.abort();
    const view = createRoot(document.getElementById('test'));
    if (!window.board) view.render(<BookedDispatch context={context} session={session} busy={false} unconfirmed={() => window.unknown = true} />);
    else {
      const {companyId, tenantId, actorId, outcome, rights, access} = context;
      const {employeeId, requirements} = outcome.work;
      const period = path => {
        const params = new URL(path, location.origin).searchParams;
        return {...context.page, entries: [], from: params.get('from'), days: Number(params.get('days')),
          people: context.page.people.map(p => ({...p, canEdit:true, teamId:requirements.teamId}))};
      };
      async function plan(path, method, data) {
        if (path.includes('/appointments?')) {
          if (window.failSwitch) throw window.failSwitch;
          return period(path);
        }
        if (path.includes('/resources?')) {
          const params = new URL(path, location.origin).searchParams;
          return {...period(path), teams:[{id:requirements.teamId,name:'Montage'}], resources:[],
            window:{day:params.get('day'),at:params.get('at'),minutes:Number(params.get('minutes'))}};
        }
        if (path.endsWith('/preview')) return {suggestions:[{window:data.first,weather:'independent'}],excluded:[]};
        if (!path.endsWith('/book')) throw Error('Unexpected board call');
        return {...outcome.entry, seriesId:data.requestId, startUtc:new Date().toISOString(),
          endUtc:new Date(Date.now()+60000).toISOString(),
          plan:{...outcome.entry.plan, ...data.window, zone:'Europe/Berlin', title:data.title}};
      }
      access.companies.push({id:'11111111-1111-4111-8111-000000000090',name:'Andere'});
      const sessions = new BoardSessions();
      window.logout = () => sessions.logout();
      window.leave = () => { sessions.invalidate(); view.render(null); };
      let login = 0;
      window.openBoard = (actor = actorId, tenant = tenantId, lifetime = 600000) => {
        const until = new Date(Date.now()+lifetime).toISOString();
        const dispatch = sessions.capture({access:'synthetic',sessionId:'test-'+(++login),expiresAt:until,absoluteEnd:until},
          {id:tenant,canManage:false},{userId:actor,tenantIds:[tenant]},actor,rights,
          async (path,method,body,signal) => {
            signal.addEventListener('abort', () => window.aborted = true, {once:true});
            const result = await window.mock(path.slice(('/tenants/'+tenant).length),method,body);
            if (method==='POST') window.returned = (window.returned || 0)+1;
            if (typeof result === 'number') throw result;
            return Response.json(result);
          },window.logout);
        view.render(<BoardPanel key={dispatch.generation} access={access} dispatch={dispatch}
          first={period(boardUrl(companyId))} api={plan} run={action=>action().catch(error=>{window.failed=error;})} clear={()=>{}} busy={false}/>);
      };
      window.openBoard(actorId, tenantId, window.lifetime);
    }
  `
}] });
const script = output.output.find(a => a.type === 'chunk' && a.isEntry).code;
const css = output.output.filter(a => a.fileName.endsWith('.css')).map(a => a.source).join('\n');
const id = n => '11111111-1111-4111-8111-' + String(n).padStart(12, '0');
const tenantId = id(1), actorId = id(2), companyId = id(3), appointmentId = id(4), employeeId = id(5);
const branchId = id(6), customerId = id(7), projectId = id(8), taskId = id(9), teamId = id(10);
const packageId = id(11), orderId = id(12), siteId = id(13), userId = id(14);
const companies = [{ id: companyId, name: 'Testbetrieb' }];
const context = { tenantId, actorId, companyId, owner: false,
  rights: { customers: true, board: true, projects: true, orders: true, resources: true },
  access: { dispatch: true, editDispatch: true, companies },
  page: { branches: [{id: branchId}], qualificationTypes: [], people: [{ id: employeeId, active: true, name: 'Mira', number: '42', branchId }] },
  outcome: { kind: 'booked', work: { employeeId, branchId, requirements: { teamId } }, entry: { id: appointmentId, employeeId, revision: 7, canEdit: true,
    endUtc: '2100-01-01T12:00Z', plan: { employeeId, branchId, status: 'planned', private: false } } } };
const project = { id: projectId, companyId, customerId, customer: 'Testkunde', name: 'Werk',
  number: 'P-1', completed: false, archived: false };
const index = { items: [project], companies, projects: true, edit: true, orders: true, listingOrders: false, next: null };
const file = { project, partial: false, closed: false, siteId: null, revision: 8,
  rights: { orders: true, edit: true, properties: true }, sites: [{id: siteId}], orders: [{ id: orderId, number: 'A-1' }],
  packages: [{ id: packageId, orderId, siteId, title: 'Ausbau', done: false }],
  schedule: { items: [{ task: { id: taskId, kind: 'task', title: 'Montage', packageId, done: false } }] } };
const link = { userId, teamId, taskId, packageId, orderId, siteId, customerId, projectId, projectRevision: 8, allocationRevision: 7 };
const head = { employeeId, userId, headRevision: 0, headState: 'none' };
const preview = { appointmentId, branchId, teamId, taskId, packageId, orderId, siteId, customerId, projectId,
  projectRevision: 8, allocationRevision: 7, candidates: [head, { ...head, employeeId: id(15), userId: id(16) }] };
const base = '/scheduling/companies/' + companyId + '/mobile-orders/appointments/' + appointmentId;
const url = base + '/dispatch-preview-v1?allocationRevision=7&customerId=' + customerId +
  '&projectId=' + projectId + '&projectRevision=8&taskId=' + taskId;
const browser = await chromium.launch({ executablePath: process.env.CRAFTOS_CHROMIUM });
try {
  const page = await browser.newPage({ viewport: { width: 390, height: 844 } });
  page.setDefaultTimeout(4000);
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  await page.route('**/*', r => r.request().isNavigationRequest()
    ? r.fulfill({ contentType: 'text/html', body: '<!doctype html><html lang="de"><body class="tenancy"><main id="test"></main></body></html>' })
    : r.abort());
  let reads, writes, responses, posts;
  await page.exposeFunction('mock', async (path, method, data) => {
    if (method === 'GET') {
      reads.push(path);
      assert.equal(data, undefined);
      if (path === '/projects/overview?orders=false&companyId=' + companyId) return index;
      if (path === '/projects/customers/' + customerId + '/projects/' + projectId + '/file') return file;
      assert.equal(path, url);
      return responses.shift() ?? preview;
    }
    assert.equal(method, 'POST');
    assert.equal(path, base + '/employees/' + employeeId);
    writes.push(data);
    return posts.shift() ?? { revision: data.revision + 1, withdrawn: data.withdraw };
  });
  const button = name => page.getByRole('button', { name, exact: true });
  async function start(queue = [], results = [], board = false, lifetime = 600000) {
    reads = []; writes = []; responses = [...queue]; posts = [...results];
    await page.goto('http://127.0.0.1/');
    await page.evaluate(value => { window.context = value.context; window.board = value.board; window.lifetime = value.lifetime; },
      { context, board, lifetime });
    await page.addStyleTag({content: css});
    await page.addScriptTag({content: script});
    if (board) await reserve();
    await expect(button('Zuordnung prüfen')).toBeVisible();
    assert.deepEqual(reads, []);
    assert.deepEqual(writes, []);
    await button('Zuordnung prüfen').click();
    await button('Testkunde · P-1 · Werk').click();
    await button('A-1 · Ausbau · Montage').click();
  }
  async function reserve() {
    await button('Einsatz planen').click();
    await page.getByLabel('Einsatz', {exact:true}).fill('Montage');
    for (const [name,value] of [['Einsatzort',branchId],['Team',teamId],['Verantwortlich',employeeId]]) {
      await page.getByRole('combobox',{name,exact:true}).selectOption(value);
    }
    await button('Zeiten prüfen').click();
    await page.getByRole('button',{name:/^Auswählen ·/}).click();
    await button('Einsatz buchen').click();
  }
  async function choose() {
    await expect(page.getByRole('group', {name: 'Eine gebuchte Person wählen'})).toBeVisible();
    const radio = page.getByRole('radio', {name: /Mira · 42/});
    await expect(radio).not.toBeChecked();
    await radio.press('Space');
  }
  const warning = page.getByText('Änderung möglicherweise gespeichert. Vor erneutem Versuch den aktuellen Stand prüfen.', {exact:true});
  // Reproduce both integration failures before testing the remaining dialog cases.
  await page.clock.install();
  await start([], [503], true);
  await choose(); await button('Freigeben').click();
  await expect(warning).toBeVisible();
  await button('Zur Plantafel').click();
  const company = page.getByRole('combobox', { name: 'Gesellschaft' });
  let failedSwitch = true;
  for (const error of [500, 403, 404, 'network']) {
    await page.evaluate(reason => { window.failSwitch = reason; }, error);
    await company.selectOption({label:'Andere'});
    await expect.poll(() => page.evaluate(() => window.failed)).toBe(error);
    await expect(company).toHaveValue(companyId);
    failedSwitch &&= await warning.isVisible();
  }
  await page.evaluate(() => window.leave());
  await expect(company).toHaveCount(0);
  await page.evaluate(() => window.openBoard());
  await expect(company).toHaveValue(companyId);
  const sameBoard = await warning.isVisible();

  let complete;
  const pending = new Promise(resolve => { complete = resolve; });
  await start([], [pending], true, 30000);
  await choose(); await button('Freigeben').click();
  await expect.poll(() => writes.length).toBe(1);
  await page.clock.fastForward(31000);
  await expect(button('Freigeben')).toHaveCount(0);
  assert(await page.evaluate(() => window.aborted));
  const expiredHidesBooking = !await page.locator('#board-result').isVisible();
  await page.evaluate(() => window.leave());
  await page.evaluate(() => window.openBoard());
  await expect(company).toHaveValue(companyId);
  const sameIdentity = await warning.isVisible();
  complete({revision:1,withdrawn:false});
  await expect.poll(() => page.evaluate(() => window.returned)).toBe(1);
  await expect(page.getByText(/Serverfreigabe/)).toHaveCount(0);
  assert.equal(writes.length, 1);
  assert.deepEqual({failedSwitch, sameBoard, expiredHidesBooking, sameIdentity},
    {failedSwitch:true, sameBoard:true, expiredHidesBooking:true, sameIdentity:true});
  await expect(warning).toBeVisible();
  await expect(page.getByRole('radio')).toHaveCount(0);
  console.log('ok - failed company load and same-board reopen preserve notice, personal expiry hides details until verified re-entry');
  let finish;
  const committed = new Promise(resolve => { finish = resolve; });
  await start([], [committed], true);
  await choose(); await button('Freigeben').click();
  await expect.poll(() => writes.length).toBe(1);
  await button('Zur Plantafel').click();
  await expect(button('Einsatz planen')).toBeVisible();
  assert(await page.evaluate(() => window.aborted));
  await expect(warning).toBeVisible();
  finish({revision:1,withdrawn:false});
  await expect.poll(() => page.evaluate(() => window.returned)).toBe(1);
  await expect(warning).toBeVisible();
  await expect(page.getByText(/Serverfreigabe/)).toHaveCount(0);
  assert.equal(writes.length, 1);
  await page.evaluate(() => window.logout());
  await expect(warning).toHaveCount(0);
  await page.evaluate(() => window.openBoard());
  await expect(company).toHaveValue(companyId);
  await expect(warning).toHaveCount(0);
  console.log('ok - returning to the board during POST retains only a neutral warning until logout');

  let lateNavigation;
  await start([], [new Promise(resolve => { lateNavigation = resolve; })], true);
  await choose(); await button('Freigeben').click();
  await expect.poll(() => writes.length).toBe(1);
  await page.evaluate(() => window.leave());
  await expect(page.locator('#board-result')).toHaveCount(0);
  await page.evaluate(() => window.openBoard());
  await expect(warning).toBeVisible();
  await expect(page.getByRole('radio')).toHaveCount(0);
  lateNavigation({ revision: 1, withdrawn: false });
  await expect.poll(() => page.evaluate(() => window.returned)).toBe(1);
  await expect(warning).toBeVisible();
  assert.equal(writes.length, 1);
  assert.equal(reads.filter(r => r === url).length, 2);
  console.log('ok - navigation during a sent POST survives unmount without automatic recheck or retry');
  await start();
  await expect(page.getByRole('radio', {name: /Personal-ID/})).toHaveCount(1);
  assert(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  await choose();
  assert.equal(writes.length, 0);
  await button('Freigeben').evaluate(b => { b.click(); b.click(); });
  await expect(page.getByRole('status')).toHaveText('Mira · 42 · Serverfreigabe bestätigt.');
  assert.equal(writes.length, 1);
  assert.equal(reads.filter(r => r === url).length, 2);
  assert.match(writes[0].requestId, /^[0-9a-f-]{36}$/);
  assert.deepEqual(writes[0], { requestId: writes[0].requestId, revision: 0, withdraw: false, branchId, link });
  console.log('ok - 390px, accessible choices, keyboard, one exact write despite double activation');
  for (const code of [401, 403, 404, 409]) {
    await start([code]);
    await expect(page.getByRole('alert')).toBeVisible();
    await expect(page.getByRole('radio')).toHaveCount(0);
    assert.equal(writes.length, 0);
  }
  for (const denial of [403, { ...preview, projectRevision: 99 }]) {
    await start([preview, denial]); await choose(); await button('Freigeben').click();
    await expect(page.getByRole('alert')).toBeVisible();
    assert.equal(writes.length, 0);
  }
  console.log('ok - 401/403/404/409 and denied or mismatched fresh check');
  const replacement = { ...preview, candidates: [{ ...head, headRevision: 4, headState: 'replacement-required' }] };
  await start([preview, replacement]); await choose(); await button('Freigeben').click();
  await expect(page.getByRole('alert')).toContainText('Stand geändert');
  assert.equal(writes.length, 0);
  await choose(); await button('Zuordnung ersetzen').click();
  await expect(page.getByRole('alert')).toContainText('Stand geändert');
  assert.equal(writes.length, 0);
  await start([preview, preview, replacement, replacement], [409]); await choose(); await button('Freigeben').click();
  await expect(page.getByRole('alert')).toContainText('Stand geändert');
  assert.equal(writes.length, 1);
  assert.equal(reads.filter(r => r === url).length, 3);
  await choose(); await button('Zuordnung ersetzen').click();
  await expect(page.getByRole('status')).toHaveText('Mira · 42 · Serverfreigabe bestätigt.');
  assert.equal(reads.filter(r => r === url).length, 4);
  assert.equal(writes.length, 2);
  assert.equal(writes[1].revision, 4);
  assert.equal(await page.evaluate(() => !!window.unknown), false);
  assert.notEqual(writes[0].requestId, writes[1].requestId);
  console.log('ok - stale confirmation and POST conflict both reset choice, explicit new request only');
  const current = { ...preview, candidates: [{ ...head, headRevision: 7, headState: 'current' }] };
  await start([current, current]); await choose(); await button('Freigabe entziehen').click();
  await expect(page.getByRole('status')).toHaveText('Mira · 42 · Serverfreigabe entzogen.');
  assert.deepEqual(writes, [{ requestId: writes[0].requestId, revision: 7, withdraw: true, branchId, link: null }]);
  await start([], [503], true); await choose(); await button('Freigeben').click();
  await expect(warning).toBeVisible();
  await expect(button('Freigeben')).toHaveCount(0);
  assert.equal(writes.length, 1);
  await expect(page.getByRole('radio')).toHaveCount(0);
  await expect(button('Zuordnung prüfen')).toBeVisible();
  await button('Zuordnung prüfen').click();
  await button('Testkunde · P-1 · Werk').click();
  await button('A-1 · Ausbau · Montage').click();
  await expect(page.getByRole('radio', {name: /Mira/})).not.toBeChecked();
  assert.equal(reads.filter(r => r === url).length, 3);
  assert.equal(writes.length, 1);
  await button('Zur Plantafel').click();
  await expect(warning).toBeVisible();
  await page.getByRole('combobox', { name: 'Gesellschaft' }).selectOption({label:'Andere'});
  await expect(warning).toHaveCount(0);
  await page.getByRole('combobox', { name: 'Gesellschaft' }).selectOption(companyId);
  await expect(warning).toHaveCount(0);
  console.log('ok - withdrawal only for current head, no silent retry after uncertain result');
  await start([], [403]); await choose(); await button('Freigeben').click();
  await expect(page.getByRole('alert')).toContainText('Berechtigung');
  await expect(page.getByRole('radio')).toHaveCount(0);
  assert.equal(writes.length, 1);
  await start([{ ...preview, candidates: [] }]);
  await expect(page.getByText('Für diese Aufgabe ist keine gebuchte Person verfügbar.')).toBeVisible();
  await expect(page.getByRole('radio')).toHaveCount(0);
  assert.equal(writes.length, 0);
  console.log('ok - POST refusal discards selection, empty result has no command');
  for (const fresh of [{ ...preview, candidates: preview.candidates.slice(1) },
    { ...preview, candidates: [{ ...head, userId: id(17) }] }]) {
    await start([preview, fresh]); await choose(); await button('Freigeben').click();
    await expect(page.getByRole('alert')).toContainText('Stand geändert');
    await expect(page.getByRole('radio')).not.toBeChecked();
    await expect(button('Freigeben')).toHaveCount(0);
    assert.equal(writes.length, 0);
  }
  console.log('ok - removed person or changed account never selects a substitute');
  let release;
  const delayed = new Promise(resolve => { release = resolve; });
  await start([preview, delayed]); await choose(); await button('Freigeben').click();
  await expect.poll(() => reads.filter(r => r === url).length).toBe(2);
  await page.evaluate(() => window.revoke());
  release(preview);
  await expect(page.getByRole('region')).toHaveCount(0);
  assert(await page.evaluate(() => window.aborted));
  assert.equal(await page.evaluate(() => !!window.unknown), false);
  assert.equal(writes.length, 0);
  console.log('ok - scope cancellation during pending final GET, late response ignored, no write');
  const boardRead = new Promise(resolve => { release = resolve; });
  await start([preview, boardRead], [], true); await choose(); await button('Freigeben').click();
  await expect.poll(() => reads.filter(r => r === url).length).toBe(2);
  await button('Zur Plantafel').click();
  await expect(button('Einsatz planen')).toBeVisible();
  release(preview);
  await expect(warning).toHaveCount(0);
  assert(await page.evaluate(() => window.aborted));
  assert.equal(writes.length, 0);
  console.log('ok - returning to board during GET triggers no warning');
  await start([], [], true); await choose(); await button('Freigeben').click();
  await expect(page.getByText(/Serverfreigabe bestätigt/)).toBeVisible();
  await button('Zur Plantafel').click();
  await expect(button('Einsatz planen')).toBeVisible();
  await expect(warning).toHaveCount(0);
  assert.equal(writes.length, 1);
  console.log('ok - exact receipt and subsequent return leave no pending warning');
  await start(); await choose();
  await expect(button('Freigeben')).toBeVisible();
  await page.clock.fastForward(61000);
  await expect(page.getByRole('region')).toHaveCount(0);
  assert.equal(await page.evaluate(() => !!window.unknown), false);
  assert.equal(writes.length, 0);
  console.log('ok - expiry removes confirmation without a write');
  await start([], [], true); await choose();
  await expect(button('Freigeben')).toBeVisible();
  await page.clock.fastForward(61000);
  await expect(button('Freigeben')).toHaveCount(0);
  await expect(warning).toHaveCount(0);
  assert.equal(writes.length, 0);
  console.log('ok - expiry before POST leaves no warning on the personal board');
  let resolveOld;
  const late = new Promise(resolve => { resolveOld = resolve; });
  await start([], [late, { revision: 7, withdrawn: false }], true);
  await choose(); await button('Freigeben').click();
  await expect.poll(() => writes.length).toBe(1);
  await page.clock.fastForward(61000);
  await expect(warning).toBeVisible();
  await expect(page.getByRole('radio')).toHaveCount(0);
  await expect(button('Freigeben')).toHaveCount(0);
  assert.equal(writes.length, 1);
  // Rebind twice without a reload. A new person does not inherit the old warning.
  await page.evaluate(actor => window.openBoard(actor), id(30));
  await expect(warning).toHaveCount(0);
  await reserve();
  await button('Zuordnung prüfen').click();
  await button('Testkunde · P-1 · Werk').click();
  await button('A-1 · Ausbau · Montage').click();
  await choose(); await button('Freigeben').click();
  await expect(warning).toBeVisible();
  await expect(page.getByRole('radio')).toHaveCount(0);
  assert.equal(writes.length, 2);
  assert.notEqual(writes[0].requestId, writes[1].requestId);
  resolveOld({revision:1,withdrawn:false});
  await expect.poll(() => page.evaluate(() => window.returned)).toBe(2);
  await expect(warning).toBeVisible();
  await expect(page.getByText(/Serverfreigabe/)).toHaveCount(0);
  await page.evaluate(([actor,tenant]) => window.openBoard(actor,tenant), [id(30),id(31)]);
  await expect(warning).toHaveCount(0);
  assert.equal(writes.length, 2);
  console.log('ok - lease expiry during POST, bad receipt and late success cannot cross personal or tenant scope');
  assert.deepEqual(errors, []);
} finally {
  await browser.close();
}
