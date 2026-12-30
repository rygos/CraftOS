// Standalone synthetic browser test. Build only this component in memory; no app route or server.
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
    import './src/style.css';
    import './src/workspaces.css';
    const controller = new AbortController();
    const {context} = window;
    const session = {
      tenantId: context.tenantId, actorId: context.actorId, companyId: context.companyId,
      generation: 1, signal: controller.signal, current: () => !controller.signal.aborted,
      expiresAt: Date.now() + 60000,
      api: async (path, method, data, signal) => {
        signal.addEventListener('abort', () => window.aborted = true, { once: true });
        const result = await window.mock(path, method, data);
        if (typeof result === 'number') throw result;
        return result;
      }
    };
    window.revoke = () => controller.abort();
    const view = createRoot(document.getElementById('test'));
    view.render(<BookedDispatch context={context} session={session} busy={false} />);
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
  async function start(queue = [], results = []) {
    reads = []; writes = []; responses = [...queue]; posts = [...results];
    await page.goto('http://127.0.0.1/');
    await page.evaluate(value => { window.context = value; }, context);
    await page.addStyleTag({content: css});
    await page.addScriptTag({content: script});
    await expect(button('Zuordnung prüfen')).toBeVisible();
    assert.deepEqual(reads, []);
    assert.deepEqual(writes, []);
    await button('Zuordnung prüfen').click();
    await button('Testkunde · P-1 · Werk').click();
    await button('A-1 · Ausbau · Montage').click();
  }
  async function choose() {
    await expect(page.getByRole('group', {name: 'Eine gebuchte Person wählen'})).toBeVisible();
    const radio = page.getByRole('radio', {name: /Mira · 42/});
    await expect(radio).not.toBeChecked();
    await radio.press('Space');
  }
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
  assert.notEqual(writes[0].requestId, writes[1].requestId);
  console.log('ok - stale confirmation and POST conflict both reset choice, explicit new request only');
  const current = { ...preview, candidates: [{ ...head, headRevision: 7, headState: 'current' }] };
  await start([current, current]); await choose(); await button('Freigabe entziehen').click();
  await expect(page.getByRole('status')).toHaveText('Mira · 42 · Serverfreigabe entzogen.');
  assert.deepEqual(writes, [{ requestId: writes[0].requestId, revision: 7, withdraw: true, branchId, link: null }]);
  await start([], [503]); await choose(); await button('Freigeben').click();
  await expect(page.getByRole('alert')).toContainText('Ergebnis unklar');
  await expect(button('Freigeben')).toHaveCount(0);
  assert.equal(writes.length, 1);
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
  assert.equal(writes.length, 0);
  console.log('ok - scope cancellation during pending final GET, late response ignored, no write');
  await page.clock.install();
  await start(); await choose();
  await expect(button('Freigeben')).toBeVisible();
  await page.clock.fastForward(61000);
  await expect(page.getByRole('region')).toHaveCount(0);
  assert.equal(writes.length, 0);
  console.log('ok - expiry removes confirmation without a write');
  assert.deepEqual(errors, []);
} finally {
  await browser.close();
}
