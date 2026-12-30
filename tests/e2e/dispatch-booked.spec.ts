import { expect, test, type APIRequestContext, type Request } from '@playwright/test';
import { dispatchFixture } from './dispatchFixture';
import { navigate } from './navigation';
import { checkPlanning } from './planning';

let api: APIRequestContext;
let fixture: Awaited<ReturnType<typeof dispatchFixture>>;

test.beforeAll(async ({ playwright, baseURL }) => {
  api = await playwright.request.newContext({ baseURL });
  fixture = await dispatchFixture(api);
});
test.afterAll(async () => { await api?.dispose(); });

test('one explicit personal release from a real team booking after migration', async ({ page }) => {
  const { a, b, mobile, branchId, refs, revoke } = fixture;
  await fixture.signIn(page);
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const select = (name: string) => page.getByRole('combobox', { name, exact: true });
  const calls: Request[] = [];
  page.on('request', request => {
    if (new URL(request.url()).pathname.includes('/mobile-orders')) calls.push(request);
  });
  await navigate(page, 'Plantafel');
  await page.getByLabel('Datum', { exact: true }).fill('2031-02-03');
  await button('Anzeigen').click();
  await page.locator('[data-placement="2031-02-03"] .board-date').click();
  await select('Einsatzort').selectOption(branchId);
  await button('14:00 Uhr · Einsatz planen').click();
  await page.getByLabel('Einsatz', { exact: true }).fill('Teamtermin');
  await select('Team').selectOption(refs.teamId);
  await select('Verantwortlich').selectOption(a.employeeId);
  await page.getByLabel('Zeitfenster', { exact: true }).fill('1');
  await button('Zeiten prüfen').click();
  await page.getByRole('button', { name: /^Auswählen .*14:00 Uhr$/ }).click();
  const booked = page.waitForResponse(response => response.url().endsWith('/resources/book'));
  await button('Einsatz buchen').click();
  const response = await booked;
  const { id, revision, seriesId } = await response.json();
  expect(seriesId).toBe(response.request().postDataJSON().requestId);
  expect(revision).toBeGreaterThan(0);
  const appointment = mobile + '/appointments/' + id;
  const preview = appointment + '/dispatch-preview-v1?allocationRevision=' + revision +
    '&customerId=' + refs.customerId + '&projectId=' + refs.projectId +
    '&projectRevision=' + refs.projectRevision + '&taskId=' + refs.taskId;
  const target = appointment + '/employees/' + a.employeeId;
  const none = { items: [], next: null };
  const person = page.getByRole('radio', { name: /Test MA-01/ });
  const requests: string[] = [];

  async function checkCall(index: number, method: string, path: string, status = 200) {
    const request = calls[index];
    expect(request.method()).toBe(method);
    expect(request.url()).toBe(new URL(path, page.url()).href);
    const response = await request.response();
    expect(response?.status()).toBe(status);
    expect(response?.headers()['cache-control']).toBe('no-store');
    return response!;
  }

  async function heads(index: number, headRevision: number, headState: string) {
    const response = await checkCall(index, 'GET', preview);
    expect(calls[index].postData()).toBeNull();
    const { candidates, ...data } = await response.json();
    expect(data).toEqual({ appointmentId: id, allocationRevision: revision, branchId, ...refs });
    expect(candidates).toHaveLength(2);
    expect(candidates).toEqual(expect.arrayContaining([
      { employeeId: a.employeeId, userId: a.userId, headRevision, headState },
      { employeeId: b.employeeId, userId: b.userId, headRevision: 0, headState: 'none' }
    ]));
  }

  async function confirm(index: number, withdraw: boolean) {
    await expect(person).not.toBeChecked();
    await person.check();
    expect(calls).toHaveLength(index);
    await button(withdraw ? 'Freigabe entziehen' : 'Freigeben').click();
    await expect(page.getByRole('region', { name: 'Mobiler Auftrag' }).getByRole('status'))
      .toHaveText('Test MA-01 · MA-01 · Serverfreigabe ' + (withdraw ? 'entzogen.' : 'bestätigt.'));
    expect(calls).toHaveLength(index + 2);
    await heads(index, withdraw ? 1 : 0, withdraw ? 'current' : 'none');
    const response = await checkCall(index + 1, 'POST', target);
    const body = calls[index + 1].postDataJSON();
    expect(body.requestId).toMatch(/^[0-9a-f-]{36}$/);
    expect(requests).not.toContain(body.requestId);
    requests.push(body.requestId);
    expect(body).toEqual({ requestId: body.requestId, revision: withdraw ? 1 : 0, withdraw, branchId,
      link: withdraw ? null : { ...refs, userId: a.userId, allocationRevision: revision } });
    expect(await response.json()).toEqual({ revision: withdraw ? 2 : 1, withdrawn: withdraw });
  }

  await button('Zuordnung prüfen').click();
  await button('Test Elbe · P-486 · Werk').click();
  expect(calls).toHaveLength(0);
  await button('A-486 · Ausbau · Einbau').click();
  await expect(page.getByRole('radio')).toHaveCount(2);
  await heads(0, 0, 'none');
  await checkPlanning(page);
  expect(await a.own()).toEqual(none);
  expect(await b.own()).toEqual(none);
  await confirm(1, false);
  expect(await a.own()).toEqual({ items: [{ assignmentId: expect.any(String),
    assignmentRevision: 1, orderNumber: 'A-486' }], next: null });
  expect(await b.own()).toEqual(none);
  await button('Stand erneut prüfen').click();
  await expect(person).toBeVisible();
  await heads(3, 1, 'current');
  await confirm(4, true);
  await button('Stand erneut prüfen').click();
  await expect(person).toBeVisible();
  await heads(6, 2, 'withdrawn');
  expect(await a.own()).toEqual(none);
  expect(await b.own()).toEqual(none);
  expect(calls).toHaveLength(7);

  // Loss of the individual right after selection must stop before another POST.
  await person.check();
  await revoke();
  await button('Erneut freigeben').click();
  await expect(page.getByRole('alert')).toContainText('Berechtigung');
  await checkCall(7, 'GET', preview, 403);
  await expect(page.getByRole('radio')).toHaveCount(0);
  expect(calls).toHaveLength(8);
  expect(await a.own()).toEqual(none);
  expect(await b.own()).toEqual(none);
});
