import { verifyContract } from './contracts';
import { navigate } from './navigation';
import { openPlanning } from './planning';
import { expect, test, type Page } from '@playwright/test';
import axeCore from 'axe-core';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { randomBytes } from 'node:crypto';

declare const axe: typeof axeCore;
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
const input = (page: Page, name: string) => page.getByLabel(name, { exact: true });

async function connect(page: Page) {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  await page.goto('/mandanten');
  await input(page, 'Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
  await button(page, 'Verbinden').click();
  await expect(page.getByTestId('account-id')).toBeVisible();
}

async function start(page: Page, name: string) {
  await input(page, 'Neuer Mandantenname').fill('Vertrieb ' + name);
  await button(page, 'Mandant anlegen').click();
  const tenant = await page.getByTestId('tenant-id').innerText();
  await navigate(page, 'Unternehmensstruktur');
  await button(page, 'Neue Gesellschaft').click();
  await input(page, 'Firmenname').fill('Lichtwerk');
  await input(page, 'Rechtsform').fill('KG');
  await input(page, 'Sitz').fill('Flensburg');
  await button(page, 'Gesellschaft speichern').click();
  await expect(page.getByRole('heading', { name: 'Lichtwerk', exact: true })).toBeVisible();
  await navigate(page, 'Mandanten');
  await navigate(page, 'Kundenstamm');
  await button(page, 'Kunde anlegen').click();
  await input(page, 'Kundennummer').fill('K-10');
  await input(page, 'Kundenname').fill(name);
  await page.getByRole('combobox', { name: 'Kundenart', exact: true }).selectOption('prospect');
  await button(page, 'Kunde speichern').click();
  await button(page, 'Aktivitäten und Vertrieb').click();
  await expect(page.locator('#activity-history')).toBeVisible();
  return tenant;
}

async function audit(page: Page) {
  await page.setViewportSize({ width: 320, height: 720 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  expect(await page.getByRole('main').evaluate(el => el.scrollWidth - el.clientWidth)).toBe(0);
  await page.addScriptTag({ content: axeCore.source });
  const errors = await page.evaluate(async () => {
    const report = await axe.run({ runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] });
    return report.violations.map(v => ({ rule: v.id, elements: v.nodes.map(node => node.target) }));
  });
  expect(errors).toEqual([]);
}

test('opens a message and qualifies a lead with private notes and dated terms after migration', async ({ page }) => {
  await connect(page);
  await start(page, 'Werft');
  await button(page, 'Nachricht dokumentieren').click();
  await page.getByRole('combobox', { name: 'Geltungsbereich' }).selectOption({ label: 'Lichtwerk' });
  await input(page, 'Betreff').fill('Anlieferung');
  await input(page, 'Nachrichteninhalt').fill('Zufahrt über den Hof');
  await button(page, 'Nachricht speichern').click();
  await button(page, 'Anlieferung').click();
  await expect(page.getByText('Zufahrt über den Hof')).toBeVisible();
  await button(page, 'Aufgabe aus Nachricht').click();
  await input(page, 'Aufgabentitel').fill('Schlüssel abholen');
  await page.getByRole('combobox', { name: 'Zuständig', exact: true }).selectOption({ index: 1 });
  await input(page, 'Fällig am').fill('2027-01-05');
  await button(page, 'Aufgabe anlegen').click();
  await expect(page.locator('#created-assignment')).toBeVisible();
  await button(page, 'Zur Historie').click();
  await button(page, 'Interne Aufgaben').click();
  await expect(page.getByText('05.01.2027', { exact: true })).toBeVisible();
  await button(page, 'Originalnachricht zu Schlüssel abholen').click();
  await expect(page.getByText('Zufahrt über den Hof')).toBeVisible();
  await button(page, 'Zu den internen Aufgaben').click();
  await audit(page);
  await button(page, 'Erledigen Schlüssel abholen').click();
  await expect(page.getByText('Keine offenen Aufgaben.')).toBeVisible();
  await button(page, 'Erledigt').click();
  await expect(page.getByText('Schlüssel abholen', { exact: true })).toBeVisible();
  await button(page, 'Notizen').click();
  await input(page, 'Gesprächsnotiz').fill('Rückruf am Freitag');
  await button(page, 'Notiz speichern').click();
  await expect(page.getByText('Rückruf am Freitag')).toBeVisible();
  await button(page, 'Historie').click();
  await button(page, 'Private Notiz').click();
  await expect(page.getByText('Rückruf am Freitag')).toBeVisible();

  await button(page, 'Pipeline').click();
  await button(page, 'Verkaufschance anlegen').click();
  await input(page, 'Vorhaben').fill('Solardach');
  await input(page, 'Wiedervorlage').fill('2026-03-15');
  await button(page, 'Verkaufschance speichern').click();
  await button(page, 'Bearbeiten: Solardach').click();
  await input(page, 'Qualifizierung').fill('Angebot angefragt');
  await button(page, 'Verkaufschance speichern').click();
  await input(page, 'Fällig bis einschließlich').fill('2026-03-15');
  await button(page, 'Wiedervorlagen suchen').click();
  const leads = page.getByRole('table', { name: 'Verkaufschancen des Kunden' });
  const lead = leads.getByRole('row').filter({ hasText: 'Angebot angefragt' });
  await expect(lead.getByText('Qualifiziert', { exact: true })).toBeVisible();
  await expect(lead.locator('time')).toHaveText('15.03.2026');
  await expect(lead.locator('time')).toHaveAttribute('datetime', '2026-03-15');
  await button(page, 'Konditionen').click();
  await button(page, 'Gruppe anlegen').click();
  await input(page, 'Gruppenkürzel').fill('B');
  await input(page, 'Gruppenname').fill('Bestandskunden');
  await button(page, 'Speichern').click();
  await button(page, 'Gruppe zuordnen').click();
  await page.getByRole('combobox', { name: 'Kundengruppe' }).selectOption({ label: 'Bestandskunden · B' });
  await input(page, 'Gültig ab').fill('2026-03-01');
  await button(page, 'Speichern').click();
  await button(page, 'Kondition anlegen').click();
  await page.getByRole('combobox', { name: 'Kondition für' }).selectOption({ label: 'Bestandskunden · B' });
  await input(page, 'Gültig ab').fill('2026-03-01');
  await input(page, 'Leistungscode').fill('LAB');
  await input(page, 'Einzelpreis').fill('42,70');
  await input(page, 'Rabatt in Prozent').fill('7,5');
  await button(page, 'Speichern').click();
  await expect(page.locator('#sales-terms')).toBeVisible();
  await input(page, 'Leistungscode').fill('LAB');
  await input(page, 'Stichtag').fill('2026-04-10');
  await button(page, 'Preis prüfen').click();
  await expect(page.getByText('42,7000 EUR · 7,5 % Rabatt', { exact: true })).toBeVisible();
  await audit(page);
  await navigate(page, 'Abmelden');
  await expect(page.getByText('Bestandskunden', { exact: true })).toHaveCount(0);
});

async function preparePortal(page: Page, customer: Page) {
  await connect(page);
  const handle = 'feedback.' + randomBytes(5).toString('hex');
  await page.getByRole('button', { name: /^Mein Profil\b/ }).click();
  await button(page, 'Benutzerverwaltung').click();
  await button(page, 'Neuer Benutzer').click();
  await input(page, 'Benutzername').fill(handle);
  await input(page, 'Anzeigename').fill('Portal');
  await button(page, 'Benutzer speichern').click();
  await button(page, 'Aktivierungscode für ' + handle).click();
  const code = await input(page, 'Einmalcode').inputValue();
  await button(page, 'Anzeige schließen').click();
  await navigate(page, 'Abmelden');
  await customer.goto('/mandanten');
  await button(customer, 'Konto aktivieren').click();
  await input(customer, 'Aktivierungscode').fill(code);
  await input(customer, 'Neues Passwort').fill(randomBytes(28).toString('base64url'));
  await input(customer, 'Gerätename').fill('Mobilgerät');
  await button(customer, 'Aktivieren und anmelden').click();
  return customer.getByTestId('account-id').innerText();
}

test('accepts a portal review on one released order and returns it to CRM after migration', async ({ page, browser }) => {
  test.setTimeout(60_000);
  const customer = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  try {
    const person = await preparePortal(page, customer);
    await connect(page);
    const tenant = await start(page, 'Hofbau');
    await button(page, 'Auftrag erfassen').click();
    await page.getByRole('combobox', { name: 'Geltungsbereich' }).selectOption({ label: 'Lichtwerk' });
    await input(page, 'Auftragsnummer').fill('A-42');
    await input(page, 'Auftragstitel').fill('Neue Leitungen');
    await button(page, 'Auftrag speichern').click();
    await button(page, 'A-42 · Neue Leitungen').click();
    await input(page, 'Konto-ID des Kunden').fill(person);
    await input(page, 'Bezeichnung im Portal').fill('Anschluss im Haus');
    await button(page, 'Vorgang freigeben').click();
    await expect(page.getByText('Anschluss im Haus', { exact: true })).toBeVisible();
    await navigate(customer, 'Kundenportal');
    const casesPath = '/api/v1/portal/' + tenant + '/cases';
    const tenantInput = input(customer, 'Mandanten-ID des Betriebs');
    await tenantInput.fill(tenant);
    let releaseRead!: () => void;
    let observeRead!: () => void;
    const heldRead = new Promise<void>(resolve => { observeRead = resolve; });
    const resumeRead = new Promise<void>(resolve => { releaseRead = resolve; });
    await customer.route(url => url.pathname === casesPath && !url.search, async route => {
      observeRead();
      await resumeRead;
      await route.continue();
    }, { times: 1 });
    try {
      await button(customer, 'Meine Vorgänge anzeigen').click();
      await heldRead;
      await expect(tenantInput).toBeDisabled();
      await expect(button(customer, 'Bewerten: Anschluss im Haus')).toHaveCount(0);
    } finally { releaseRead(); }
    await expect(customer.getByText('Anschluss im Haus')).toBeVisible();
    await expect(tenantInput).toBeEnabled();

    // Editing the current input must immediately remove previously read
    // grants. No request for the synthetic other input is made.
    const otherInput = '10000000-0000-4000-8000-000000000001';
    expect(otherInput).not.toBe(tenant);
    let otherReads = 0;
    await customer.route(url => url.pathname === '/api/v1/portal/' + otherInput + '/cases', route => {
      otherReads++;
      return route.abort('failed');
    });
    await tenantInput.fill(otherInput);
    await expect(tenantInput).toHaveValue(otherInput);
    await expect(customer.getByText('Anschluss im Haus')).toHaveCount(0);
    await expect(button(customer, 'Bewerten: Anschluss im Haus')).toHaveCount(0);
    await tenantInput.fill(tenant);
    await expect(customer.getByText('Anschluss im Haus')).toHaveCount(0);
    await button(customer, 'Meine Vorgänge anzeigen').click();
    await expect(customer.getByText('Anschluss im Haus')).toBeVisible();
    expect(otherReads).toBe(0);
    await expect(button(customer, 'Auftragsbestätigung als PDF')).toHaveCount(0);
    await button(page, 'Auftragsbestätigung').click();
    await expect(page.locator('#order-letter')).toContainText('A-42');
    await expect(page.getByText(/ohne Preisangaben/)).toBeVisible();
    await button(page, 'Bestätigung ausstellen').click();
    await button(page, 'Konto prüfen').click();
    await input(page, 'Ich habe das Konto und den Inhalt geprüft.').check();
    await button(page, 'Im Portal bereitstellen').click();
    await expect(page.getByText(/Bereitgestellt am/)).toBeVisible();
    await button(customer, 'Meine Vorgänge anzeigen').click();
    const confirmation = customer.waitForEvent('download');
    await button(customer, 'Auftragsbestätigung als PDF').click();
    expect(readFileSync(await (await confirmation).path()).subarray(0, 5).toString()).toBe('%PDF-');
    await button(customer, 'Bewerten: Anschluss im Haus').click();
    await expect(customer.getByText(/Neue Leitungen/)).toHaveCount(0);
    await customer.getByRole('combobox', { name: 'Zufriedenheit' }).selectOption('5');
    await input(customer, 'Kommentar (optional)').fill('Alles sauber');
    await audit(customer);
    const ratingUrl = (url: URL) => url.pathname.startsWith(casesPath + '/') && url.pathname.endsWith('/rating');
    let posts = 0;
    let reads = 0;
    customer.on('request', request => {
      const url = new URL(request.url());
      if (request.method() === 'POST' && ratingUrl(url)) posts++;
      if (request.method() === 'GET' && url.pathname === casesPath && !url.search) reads++;
    });

    // An uncertain response requires a deliberate current list read, not
    // an optimistic rating or another POST. This request is locally aborted.
    await customer.route(ratingUrl, route => route.abort('failed'), { times: 1 });
    await button(customer, 'Bewertung abgeben').click();
    await expect(customer.getByRole('status').filter({ hasText: 'Abgabe nicht bestätigt.' })).toBeVisible();
    await expect(button(customer, 'Bewertung abgeben')).toHaveCount(0);
    await expect(customer.getByText('Bewertung abgegeben', { exact: true })).toHaveCount(0);
    expect(posts).toBe(1);
    expect(reads).toBe(0);
    await button(customer, 'Meine Vorgänge anzeigen').click();
    await expect(button(customer, 'Bewerten: Anschluss im Haus')).toBeVisible();
    expect(posts).toBe(1);
    expect(reads).toBe(1);

    // A real acknowledged POST and a separate failed list refresh must
    // preserve a confirmed save without inventing a rated row.
    await button(customer, 'Bewerten: Anschluss im Haus').click();
    await customer.getByRole('combobox', { name: 'Zufriedenheit' }).selectOption('5');
    await input(customer, 'Kommentar (optional)').fill('Alles sauber');
    await customer.route(url => url.pathname === casesPath && !url.search,
      route => route.abort('failed'), { times: 1 });
    const acknowledged = customer.waitForResponse(response =>
      response.request().method() === 'POST' && ratingUrl(new URL(response.url())));
    await button(customer, 'Bewertung abgeben').click();
    expect((await acknowledged).status()).toBe(204);
    await expect(customer.getByRole('status').filter({ hasText: 'Bewertung gespeichert. Die Vorgänge konnten nicht aktualisiert werden.' })).toBeVisible();
    await expect(button(customer, 'Bewertung abgeben')).toHaveCount(0);
    await expect(customer.getByText('Bewertung abgegeben', { exact: true })).toHaveCount(0);
    expect(posts).toBe(2);
    expect(reads).toBe(2);
    await button(customer, 'Meine Vorgänge anzeigen').click();
    await expect(customer.getByText('Bewertung abgegeben', { exact: true })).toBeVisible();
    expect(posts).toBe(2);
    expect(reads).toBe(3);
    await button(page, 'Bewertungen').click();
    await expect(page.getByText('Alles sauber', { exact: true })).toBeVisible();
    await button(page, 'Auftrag anzeigen für Bewertung 1').click();
    await expect(page.getByText('Auftrag A-42 · Neue Leitungen')).toBeVisible();
    await audit(page);
    const direct = page.getByRole('region', { name: 'Direktes Kundenfeedback' });
    const feedback = page.getByRole('region', { name: 'Bewertungen aus dem Portal' });
    await expect(direct.getByText('Direkt im Kundenstamm erfasste Rückmeldungen dieses Kunden im Mandanten.')).toBeVisible();
    await expect(direct.getByText(/0 Bewertungen · Kein Mittelwert/)).toBeVisible();
    await expect(direct.getByText('0 Einträge geladen.')).toBeVisible();
    await expect(feedback.getByText('Rückmeldungen zu Aufträgen dieses Kunden aus den beim Abruf berücksichtigten Gesellschaften.')).toBeVisible();
    await expect(feedback.getByText(/5 von 5 Punkten im Mittel · 1 Bewertung/)).toBeVisible();
    await expect(feedback.getByText('1 Eintrag geladen.')).toBeVisible();
    await verifyContract(page, customer, audit);
    await navigate(customer, 'Abmelden');
  } finally { await customer.close(); }
});

test('portal feedback navigation displays the current page and totals after migration', async ({ page, browser }) => {
  test.setTimeout(60_000);
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const owner = readFileSync(join(directory, 'a'), 'utf8').trim();
  const member = readFileSync(join(directory, 'b'), 'utf8').trim();
  const reader = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  type Revision = { revision: number };
  type Organization = Revision & { selected: { id: string } };
  type RatingPage = { count: number; stars: number; next: string | null;
    items: { orderId: string; companyId: string; score: number; comment: string; submittedAt: string }[] };
  async function call<T>(access: string | undefined, path: string, method = 'GET', data?: object, status = 200): Promise<T> {
    const response = await page.request.fetch(path, {
      method, ...(access ? { headers: { Authorization: `Bearer ${access}` } } : {}), ...(data ? { data } : {})
    });
    expect(response.status(), 'Synthetic feedback fixture request').toBe(status);
    return status === 204 ? undefined as T : await response.json() as T;
  }
  try {
    const peer = await call<{ userId: string }>(member, '/api/v1/tenants');
    const name = 'Bewertungsseiten ' + randomBytes(5).toString('hex');
    const tenant = await call<Revision & { id: string }>(owner, '/api/v1/tenants', 'POST',
      { requestId: crypto.randomUUID(), name }, 201);
    const root = '/api/v1/tenants/' + tenant.id;
    const membership = await call<Revision>(owner, root + '/members/' + peer.userId + '?revision=' + tenant.revision, 'PUT');
    const companies = root + '/organization/companies';
    const west = await call<Organization>(owner, companies, 'POST',
      { name: 'West', legalForm: 'GmbH', seat: 'Eutin', revision: membership.revision });
    const east = await call<Organization>(owner, companies, 'POST',
      { name: 'Ost', legalForm: 'GmbH', seat: 'Eutin', revision: west.revision });
    const grantedWest = await call<Organization>(owner, companies + '/' + west.selected.id + '/members/' + peer.userId,
      'PUT', { revision: east.revision });
    await call<Organization>(owner, companies + '/' + east.selected.id + '/members/' + peer.userId,
      'PUT', { revision: grantedWest.revision });
    const matrix = await call<Revision & { members: { userId: string; membershipId: string }[] }>(owner, root + '/permissions');
    const binding = matrix.members.find(entry => entry.userId === peer.userId);
    expect(binding).toBeDefined();
    await call(owner, root + '/permissions/members/' + peer.userId, 'PUT', {
      revision: matrix.revision, membershipId: binding!.membershipId, roleIds: [],
      allow: ['crm.customers.read', 'crm.feedback.read', 'projects.orders.read'], deny: []
    });
    const { customer } = await call<{ customer: { id: string } }>(owner, root + '/crm/customers', 'POST',
      { requestId: crypto.randomUUID(), customer: { number: 'K-1', kind: 'prospect', name: 'Seitenprobe' } }, 201);
    const orders = root + '/projects/customers/' + customer.id + '/orders';
    const releases = root + '/portal/customers/' + customer.id;
    const ratings = releases + '/ratings';

    const portalAccount = await call<{ id: string }>(owner, '/api/v1/users', 'POST',
      { handle: 'feedback.' + randomBytes(5).toString('hex'), displayName: 'Portal-Testkonto' }, 201);
    const activation = await call<{ code: string }>(owner, '/api/v1/users/' + portalAccount.id + '/activation', 'POST');
    const session = await call<{ access: string }>(undefined, '/api/v1/auth/activate', 'POST',
      { code: activation.code, password: randomBytes(28).toString('base64url'), device: 'Portal-Testgerät' });
    const previews = new Map<string, string>();
    const comments: string[] = [];
    // Distinct orders and ordinary one-review-per-grant commands in the isolated lab.
    for (let index = 1; index <= 26; index++) {
      const companyId = index <= 13 ? west.selected.id : east.selected.id;
      const number = 'P-' + index;
      const title = 'Auftragstest ' + index;
      const comment = 'Rückmeldung ' + String(index).padStart(2, '0');
      comments.push(comment);
      const order = await call<{ id: string }>(owner, orders, 'POST', { companyId, number, title });
      previews.set(order.id, 'Auftrag ' + number + ' · ' + title);
      const grant = await call<{ id: string }>(owner, releases + '/orders/' + order.id + '/grants', 'POST',
        { userId: portalAccount.id, label: title });
      await call<void>(session.access, '/api/v1/portal/' + tenant.id + '/cases/' + grant.id + '/rating', 'POST',
        { score: index <= 13 ? 2 : 4, comment }, 204);
    }
    const first = await call<RatingPage>(member, ratings);
    expect({ count: first.count, stars: first.stars, loaded: first.items.length }).toEqual({ count: 26, stars: 78, loaded: 25 });
    expect(first.next).toBeTruthy();
    const cursor = first.next!;
    const last = await call<RatingPage>(member, ratings + '?after=' + cursor);
    expect({ count: last.count, stars: last.stars, loaded: last.items.length, next: last.next })
      .toEqual({ count: 26, stars: 78, loaded: 1, next: null });
    expect(new Set([...first.items, ...last.items].map(row => row.comment))).toEqual(new Set(comments));
    const remaining = last.items[0].companyId;
    expect([west.selected.id, east.selected.id]).toContain(remaining);
    const other = remaining === west.selected.id ? east.selected.id : west.selected.id;
    const previewIndex = first.items.findIndex(row => row.companyId === other);
    expect(previewIndex).toBeGreaterThanOrEqual(0);
    const preview = previews.get(first.items[previewIndex].orderId);
    expect(preview).toBeDefined();

    await openPlanning(reader, name, 'Kundenstamm', 'b');
    await button(reader, 'Seitenprobe').click();
    function pageUrl(url: URL, after: string | null): boolean {
      return url.pathname === ratings && (after === null ? url.search === '' : url.search === '?after=' + after);
    }
    function response(after: string | null) {
      return reader.waitForResponse(item => item.request().method() === 'GET' && pageUrl(new URL(item.url()), after));
    }
    const startPage = response(null);
    await button(reader, 'Aktivitäten und Vertrieb').click();
    const region = reader.getByRole('region', { name: 'Bewertungen aus dem Portal' });
    const summary = (result: RatingPage) => 'Zuletzt vom Server für diese Ansicht gelieferter Lesebereich: ' +
      (result.stars / result.count).toLocaleString('de-DE', { maximumFractionDigits: 2 }) + ' von 5 Punkten im Mittel · ' +
      result.count + ' Bewertungen';
    async function checkPage(pending: ReturnType<typeof response>, expected: RatingPage) {
      const received = await pending;
      expect(received.status()).toBe(200);
      expect(await received.json()).toEqual(expected);
      await expect(region.getByText(summary(expected), { exact: true })).toBeVisible();
      await expect(region.getByText(expected.items.length + (expected.items.length === 1 ? ' Eintrag geladen.' : ' Einträge geladen.'),
        { exact: true })).toBeVisible();
      await expect(region.getByRole('listitem')).toHaveCount(expected.items.length);
      const visible = new Set(expected.items.map(row => row.comment));
      for (const comment of comments) {
        const marker = region.getByText(comment, { exact: true });
        if (visible.has(comment)) await expect(marker).toBeVisible();
        else await expect(marker).toHaveCount(0);
      }
      await expect(button(reader, 'Erste Seite')).toBeEnabled();
      if (expected.next) await expect(button(reader, 'Nächste Seite')).toBeEnabled();
      else await expect(button(reader, 'Nächste Seite')).toHaveCount(0);
    }
    await checkPage(startPage, first);
    const nextPage = response(cursor);
    await button(reader, 'Nächste Seite').click();
    await checkPage(nextPage, last);
    const firstAgain = response(null);
    await button(reader, 'Erste Seite').click();
    await checkPage(firstAgain, first);
    await button(reader, 'Auftrag anzeigen für Bewertung ' + (previewIndex + 1)).click();
    await expect(region.getByText(preview!, { exact: true })).toBeVisible();
    await expect(button(reader, 'Nächste Seite')).toBeEnabled();

    // A normal company assignment change leaves the other company and member in place.
    const currentTenant = await call<Revision>(owner, root);
    await call(owner, companies + '/' + other + '/members/' + peer.userId,
      'DELETE', { revision: currentTenant.revision });
    const currentNext = await call<RatingPage>(member, ratings + '?after=' + cursor);
    const currentFirst = await call<RatingPage>(member, ratings);
    const stars = remaining === west.selected.id ? 26 : 52;
    expect({ count: currentNext.count, stars: currentNext.stars, loaded: currentNext.items.length, next: currentNext.next })
      .toEqual({ count: 13, stars, loaded: 1, next: null });
    expect(currentNext.items).toEqual(last.items);
    expect({ count: currentFirst.count, stars: currentFirst.stars, loaded: currentFirst.items.length, next: currentFirst.next })
      .toEqual({ count: 13, stars, loaded: 13, next: null });
    expect(currentFirst.items.every(row => row.companyId === remaining)).toBe(true);

    // Hold only the explicit next-page request until the pending view has rendered.
    let release!: () => void;
    const gate = new Promise<void>(resolve => { release = resolve; });
    await reader.route(url => pageUrl(url, cursor), async route => { await gate; await route.continue(); }, { times: 1 });
    const afterChange = response(cursor);
    try {
      await button(reader, 'Nächste Seite').click();
      await expect(region.getByRole('status')).toHaveText('Portalbewertungen werden geladen …');
      await expect(region.getByRole('listitem')).toHaveCount(0);
      await expect(region.getByText(preview!, { exact: true })).toHaveCount(0);
      await expect(region.getByText(/Zuletzt vom Server für diese Ansicht gelieferter Lesebereich/)).toHaveCount(0);
      await expect(region.getByText(/0 Bewertungen/)).toHaveCount(0);
      await expect(button(reader, 'Erste Seite')).toBeDisabled();
    } finally { release(); }
    await checkPage(afterChange, currentNext);
    await expect(region.getByText(preview!, { exact: true })).toHaveCount(0);

    // An interrupted explicit first-page request is not an empty successful result.
    await reader.route(url => pageUrl(url, null), route => route.abort('failed'), { times: 1 });
    await button(reader, 'Erste Seite').click();
    await expect(region.getByRole('status')).toHaveText('Portalbewertungen konnten nicht geladen werden.');
    await expect(region.getByRole('listitem')).toHaveCount(0);
    await expect(region.getByText(/Zuletzt vom Server für diese Ansicht gelieferter Lesebereich/)).toHaveCount(0);
    await expect(region.getByText(/0 Bewertungen/)).toHaveCount(0);
    await expect(button(reader, 'Erste Seite')).toBeEnabled();
    await expect(button(reader, 'Nächste Seite')).toHaveCount(0);
    const recovered = response(null);
    await button(reader, 'Erste Seite').click();
    await checkPage(recovered, currentFirst);
    await audit(reader);
  } finally { await reader.close(); }
});

test('links a scanned document to automatic folders and schedules one review after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  await connect(page);
  await start(page, 'Baukontor');
  await navigate(page, 'Mandanten');
  await navigate(page, 'Dokumentablage');
  await click('Mappe auswählen');
  await fill('Kundenname oder Nummer', 'K-10');
  await click('Kunden suchen');
  await click('K-10 · Baukontor');
  await click('Projekt anlegen');
  await fill('Projektnummer', 'P-18');
  await fill('Projektname', 'Sanierung');
  await click('Projekt speichern');
  await expect(page.getByText('Projekt angelegt.')).toBeVisible();
  await click('Mappe öffnen');
  await click('Dokument ablegen');
  await fill('Dokumenttitel', 'Abnahme Nord');
  const content = Buffer.from('Montage vollständig. <em>Nur Text</em>');
  await input(page, 'Datei auswählen').setInputFiles({ name: 'Bericht.txt', mimeType: 'text/plain', buffer: content });
  await click('Hochladen und prüfen');
  await expect(page.getByText('Geprüft und abgelegt')).toBeVisible();
  const id = await page.getByRole('region', { name: 'Abnahme Nord', exact: true }).locator('code').innerText();
  await click('Textvorschau');
  await expect(page.getByText(content.toString(), { exact: true })).toBeVisible();
  const download = page.waitForEvent('download');
  await click('Herunterladen');
  const file = await download;
  expect(file.suggestedFilename()).toBe('Bericht.txt');
  expect(readFileSync(await file.path())).toEqual(content);
  await page.getByRole('combobox', { name: 'Dokumentklasse', exact: true }).selectOption('report');
  await fill('Belegdatum', '2020-03-10');
  await page.getByRole('combobox', { name: 'Zuständig', exact: true }).selectOption('self');
  await click('Wiedervorlage speichern');
  await expect(page.getByText('Protokoll · 7 Tage · Fällig am 17.03.2020')).toBeVisible();
  await audit(page);
  for (const folder of ['Projekt · P-18 · Sanierung', 'Kunde · K-10 · Baukontor']) {
    await click(folder);
    await click('Abnahme Nord');
    await expect(page.getByText(id, { exact: true })).toBeVisible();
  }
  await click('Meine Wiedervorlagen');
  await expect(page.getByText('Fällig seit 17.03.2020')).toHaveCount(1);
  await click('Vorgang 1 öffnen');
  await click('Als erledigt markieren');
  await click('Abschluss bestätigen');
  await expect(page.getByText('Protokoll · 7 Tage · Erledigt')).toBeVisible();
  await click('Meine Wiedervorlagen');
  await expect(page.getByText('Keine fälligen Vorgänge.')).toBeVisible();
});

test('reads text from each original and returns the first scan after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  async function scan(text: string) {
    const data = await page.evaluate(value => {
      const canvas = document.createElement('canvas');
      canvas.width = 950;
      canvas.height = 240;
      const pen = canvas.getContext('2d')!;
      pen.fillStyle = 'white';
      pen.fillRect(0, 0, canvas.width, canvas.height);
      pen.fillStyle = 'black';
      pen.font = 'bold 84px sans-serif';
      pen.fillText(value, 45, 145);
      return canvas.toDataURL('image/png').split(',')[1];
    }, text);
    return { name: 'Scan.png', mimeType: 'image/png', buffer: Buffer.from(data, 'base64') };
  }
  await connect(page);
  await start(page, 'Nordbau');
  await navigate(page, 'Mandanten');
  await navigate(page, 'Dokumentablage');
  await click('Mappe auswählen');
  await fill('Kundenname oder Nummer', 'K-10');
  await click('Kunden suchen');
  await click('K-10 · Nordbau');
  await click('Mappe öffnen');
  await click('Dokument ablegen');
  await fill('Dokumenttitel', 'Raumplan');
  const first = await scan('HALLE NORD 472');
  await input(page, 'Datei auswählen').setInputFiles(first);
  await click('Hochladen und prüfen');
  await click('Versionsverlauf');
  await click('Text erkennen · Version 1');
  await expect(page.getByText('HALLE NORD 472', { exact: true })).toBeVisible();
  await click('Neue Version');
  await fill('Änderungsgrund', 'Neuer Standort');
  await input(page, 'Neue Datei · PNG').setInputFiles(await scan('HALLE WEST 835'));
  await click('Neue Version prüfen');
  await expect(page.getByText('Aktuell · Version 2')).toBeVisible();
  await expect(page.getByText('HALLE NORD 472', { exact: true })).toHaveCount(0);
  await click('Versionsverlauf');
  await click('Text erkennen · Version 2');
  await expect(page.getByText('HALLE WEST 835', { exact: true })).toBeVisible();
  await click('Text anzeigen · Version 1');
  await expect(page.getByText('HALLE NORD 472', { exact: true })).toBeVisible();
  await expect(page.getByText('HALLE WEST 835', { exact: true })).toHaveCount(0);
  const event = page.waitForEvent('download');
  await click('Version 1 herunterladen');
  expect(readFileSync(await (await event).path())).toEqual(first.buffer);
  await audit(page);
});

test('finds and opens a customer and a document in the same search after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  await connect(page);
  await start(page, 'Baugruppe Hafen');
  await navigate(page, 'Mandanten');
  await navigate(page, 'Dokumentablage');
  await click('Mappe auswählen');
  await fill('Kundenname oder Nummer', 'K-10');
  await click('Kunden suchen');
  await click('K-10 · Baugruppe Hafen');
  await click('Mappe öffnen');
  await click('Dokument ablegen');
  await fill('Dokumenttitel', 'Abnahme der Werkstatt');
  await input(page, 'Datei auswählen').setInputFiles({ name: 'Bericht.txt', mimeType: 'text/plain',
    buffer: Buffer.from('Die Beleuchtung am Hafen wurde fertiggestellt.') });
  await click('Hochladen und prüfen');
  await expect(page.getByText('Geprüft und abgelegt')).toBeVisible();
  await navigate(page, 'Mandanten');
  await page.getByRole('button', { name: /^Globale Suche\b/ }).click();
  await fill('Suchbegriff', 'Hafen');
  await click('Suchen');
  await expect(page.getByText('2 Treffer · Kunden 1 · Dokumente 1')).toBeVisible();
  await expect(page.getByText(/Beleuchtung am .*Hafen.* wurde/)).toBeVisible();
  await audit(page);
  await click('Baugruppe Hafen');
  await expect(page.locator('#customer-profile')).toHaveText('Baugruppe Hafen');
  await click('Zurück zur Suche');
  await click('Abnahme der Werkstatt');
  await click('Textvorschau');
  await expect(page.getByText('Die Beleuchtung am Hafen wurde fertiggestellt.')).toBeVisible();
  await click('Zurück zur Suche');
  await page.getByRole('combobox', { name: 'Bereich', exact: true }).selectOption('documents');
  await expect(page.locator('#search-results')).toHaveCount(0);
  await click('Suchen');
  await expect(page.getByText('1 Treffer · Kunden 0 · Dokumente 1')).toBeVisible();
  await fill('Suchbegriff', 'Unauffindbar');
  await click('Suchen');
  await expect(page.getByText('Keine passenden Einträge gefunden.')).toBeVisible();
  await expect(button(page, 'Abnahme der Werkstatt')).toHaveCount(0);
});

test('reconciles an import then confirms a customer duplicate and opens the retained source after migration', async ({ page }) => {
  await connect(page);
  await input(page, 'Neuer Mandantenname').fill('Übernahme Werkstatt');
  await button(page, 'Mandant anlegen').click();
  await navigate(page, 'Datenaustausch');
  await page.getByRole('combobox', { name: 'Datenprofil' }).selectOption('tooltime');
  const file = (text: string) => input(page, 'Importdatei').setInputFiles({
    name: 'altbestand.csv', mimeType: 'text/csv', buffer: Buffer.from(text)
  });
  const sample = 'Kundennummer;Firma;Vorname;Nachname;E-Mail;Telefon\r\n' +
    'H-10;Werkstatt am Hafen;Jana;Stahl;;+49 400\r\nH-12;Werkstatt am Hafen;Kai;Meier;;+49 410';
  await file(sample.replace('H-12', 'H-10'));
  await button(page, 'Vorschau prüfen').click();
  await expect(page.getByRole('heading', { name: 'Datei korrigieren' })).toBeVisible();
  await expect(page.getByText('Zeile 3')).toBeVisible();
  await expect(button(page, 'Import bestätigen')).toHaveCount(0);
  await file(sample);
  await button(page, 'Vorschau prüfen').click();
  await expect(page.getByRole('heading', { name: 'Vorschau', exact: true })).toBeFocused();
  await expect(button(page, 'Import bestätigen')).toBeDisabled();
  await button(page, 'Auswahl verwerfen').click();
  await file(sample);
  await button(page, 'Vorschau prüfen').click();
  await expect(page.locator('#transfer-result')).toHaveText('Vorschau');
  await audit(page);
  await input(page, 'Ich habe die Mengen und die Zuordnung geprüft.').check();
  await button(page, 'Import bestätigen').click();
  await expect(page.locator('#transfer-result')).toHaveText('Übernahme abgeschlossen');
  await page.getByRole('combobox', { name: 'Datenprofil' }).selectOption('customers');
  await page.getByRole('combobox', { name: 'Dateiformat' }).selectOption('xlsx');
  const pending = page.waitForEvent('download');
  await button(page, 'Bestand exportieren').click();
  const xlsx = await pending;
  expect(xlsx.suggestedFilename()).toBe('craftos-customers-1.xlsx');
  const data = readFileSync(await xlsx.path());
  expect(data.subarray(0, 2).toString()).toBe('PK');
  await input(page, 'Importdatei').setInputFiles({ name: 'Kunden.xlsx', mimeType: 'application/octet-stream', buffer: data });
  await button(page, 'Vorschau prüfen').click();
  await expect(page.getByText('0 neu · 2 vorhanden')).toHaveCount(2);
  await navigate(page, 'Mandanten');
  await navigate(page, 'Kundenstamm');
  const records = page.getByRole('table', { name: 'Kunden im gewählten Bestand' });
  await expect(records.getByRole('columnheader')).toHaveText(['Kunde', 'Kundennummer', 'Kundenart', 'Bestand']);
  await records.getByRole('row').filter({ hasText: 'H-10' }).getByRole('button').click();
  await button(page, 'Dubletten prüfen').click();
  await button(page, 'Vergleichen · H-12').click();
  await expect(button(page, 'Zusammenführung bestätigen')).toBeDisabled();
  await button(page, 'Vergleich abbrechen').click();
  await button(page, 'Vergleichen · H-12').click();
  await input(page, 'Kundennummer der früheren Akte').fill('H-12');
  await audit(page);
  await button(page, 'Zusammenführung bestätigen').click();
  await expect(page.getByText('Kai Meier', { exact: true })).toBeVisible();
  await button(page, 'Frühere Akten anzeigen').click();
  await button(page, 'Akte öffnen · H-12').click();
  await expect(button(page, 'Kunde reaktivieren')).toHaveCount(0);
  await button(page, 'Zum Hauptprofil · H-10 · Werkstatt am Hafen').click();
  await expect(page.getByText('Jana Stahl', { exact: true })).toBeVisible();
});

test('corrects an incomplete calculation, applies a quantity tier and prints an estimate after migration', async ({ page }) => {
  await connect(page);
  await input(page, 'Neuer Mandantenname').fill('Montage und Planung');
  await button(page, 'Mandant anlegen').click();
  await navigate(page, 'Kalkulation');
  await input(page, 'Lohnkosten je Stunde').fill('35');
  await input(page, 'Verrechnungssatz je Stunde').fill('54');
  await input(page, 'Mindestmarge in Prozent').fill('20');
  await input(page, 'Begründung').fill('Jahresvorgabe');
  await button(page, 'Vorgaben speichern').click();
  await button(page, 'Neue Kalkulation').click();
  await input(page, 'Titel').fill('Montage im Hof');
  await input(page, 'Bezeichnung').fill('Anker');
  await input(page, 'Menge').fill('10');
  await input(page, 'Preiseinheit').fill('10');
  await button(page, 'Berechnen und speichern').click();
  await expect(page.getByText('Position 1 · Anker · Preis fehlt')).toBeVisible();
  await expect(button(page, 'Voranschlag anzeigen')).toHaveCount(0);
  await button(page, 'Als Vorlage verwenden').click();
  await input(page, 'Titel').fill('Hof mit Montage');
  await input(page, 'Preis in EUR').fill('120');
  await button(page, 'Mengenstaffel ergänzen').click();
  await input(page, 'Ab Menge 1').fill('10');
  await input(page, 'Staffelpreis 1').fill('100');
  await button(page, 'Position ergänzen').click();
  const labor = page.getByRole('group', { name: 'Position 2' });
  await labor.getByLabel('Kostenart').selectOption('labor');
  await labor.getByLabel('Bezeichnung').fill('Montage');
  await input(page, 'Stunden').fill('2');
  await input(page, 'Individueller Stundensatz in EUR').fill('63,00');
  await button(page, 'Berechnen und speichern').click();
  await expect(page.getByText('Staffel ab 10 Stk')).toBeVisible();
  await expect(page.getByText('226,00 EUR', { exact: true }).first()).toBeVisible();
  await expect(page.getByText('Mindestmarge erreicht')).toBeVisible();
  await audit(page);
  await button(page, 'Voranschlag anzeigen').click();
  await expect(page.getByText('Gesamt netto 226,00 EUR')).toBeVisible();
  await expect(page.getByText('Jahresvorgabe', { exact: false })).toHaveCount(0);
  const pending = page.waitForEvent('download');
  await button(page, 'Voranschlag als PDF').click();
  const pdf = await pending;
  expect(pdf.suggestedFilename()).toMatch(/^Kostenvoranschlag-.*\.pdf$/);
  expect(readFileSync(await pdf.path()).subarray(0, 5).toString()).toBe('%PDF-');
  await button(page, 'Interne Berechnungen').click();
  await button(page, 'Montage im Hof').click();
  await expect(page.getByText('Position 1 · Anker · Preis fehlt')).toBeVisible();
  await button(page, 'Kostenvoranschläge').click();
  await expect(button(page, 'Montage im Hof')).toHaveCount(0);
  await button(page, 'Hof mit Montage').click();
  await expect(page.getByText('Gesamt netto 226,00 EUR')).toBeVisible();
});

async function prepareQuoteWorkspace(page: Page) {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  await connect(page);
  await fill('Neuer Mandantenname', 'Sanierung Nord');
  await click('Mandant anlegen');
  const tenant = await page.getByTestId('tenant-id').innerText();
  await navigate(page, 'Unternehmensstruktur');
  await click('Neue Gesellschaft');
  await fill('Firmenname', 'Werkraum Nord');
  await fill('Rechtsform', 'GmbH');
  await fill('Sitz', 'Kiel');
  await click('Gesellschaft speichern');
  await click('Unternehmenskonfiguration');
  await click('Nummernkreise und Rechenbelege aktivieren');
  await page.getByLabel('Neuer Briefkopf').fill('Werkraum Nord\nAm Markt 8\n24103 Kiel');
  await click('Briefkopf hinzufügen');
  await expect(page.getByText('Briefkopf hinzugefügt.')).toBeVisible();
  await click('Zur Gesellschaft');
  await navigate(page, 'Mandanten');
  await navigate(page, 'Dokumentvorlagen');
  await click('Werkraum Nord');
  const logo = await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = 120;
    canvas.height = 70;
    const brush = canvas.getContext('2d')!;
    brush.fillStyle = '#134538';
    brush.fillRect(12, 12, 60, 42);
    return canvas.toDataURL('image/png').split(',')[1];
  });
  for (const [name, text] of [['Inland', 'Guten Tag'], ['International', 'Good morning']]) {
    await click('Vorlage erstellen');
    await fill('Vorlagenname', name);
    await fill('Wortmarke', 'Werkraum');
    await page.getByRole('combobox', { name: 'Briefkopf', exact: true }).selectOption({ index: 1 });
    await input(page, 'Firmenlogo als PNG').setInputFiles({
      name: 'Zeichen.png', mimeType: 'image/png', buffer: Buffer.from(logo, 'base64')
    });
    await expect(page.getByRole('img', { name: 'Firmenlogo' })).toBeVisible();
    await page.getByRole('textbox', { name: 'Brieftext mit Platzhaltern' }).fill(text + '\n{{text}}');
    await click('Vorlage veröffentlichen');
    await expect(button(page, 'Brief erstellen · ' + name)).toBeVisible();
  }
  await navigate(page, 'Mandanten');
  await navigate(page, 'Kundenstamm');
  await click('Kunde anlegen');
  await fill('Kundennummer', 'AK-4');
  await fill('Kundenname', 'Bauverein Hafen');
  await page.getByRole('combobox', { name: 'Kundenart', exact: true }).selectOption('business');
  await click('Kunde speichern');
  await expect(page.locator('#customer-profile')).toBeVisible();
  await navigate(page, 'Mandanten');
  await navigate(page, 'Angebote');
  await click('Werkraum Nord');
  return tenant;
}

test('imports and reopens a GAEB draft and prices the measured quantities after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  await prepareQuoteWorkspace(page);
  await click('Leistungsverzeichnisse');
  await click('GAEB importieren');
  const picker = input(page, 'GAEB-Datei');
  await picker.setInputFiles({ name: 'Fehler.x83', mimeType: 'application/xml', buffer: Buffer.from('<GAEB>') });
  await click('Datei prüfen');
  await expect(page.getByText('Kein Import')).toBeVisible();
  await expect(button(page, 'Als Entwurf übernehmen')).toHaveCount(0);
  await picker.setInputFiles(join(process.cwd(), '../../docs/user/beispiele/Lesegarten.x83'));
  await click('Datei prüfen');
  await expect(page.locator('#gaeb-review')).toBeFocused();
  await fill('Position suchen', '30.0010');
  await expect(page.getByText('Keine passende Position.', { exact: false })).toBeVisible();
  await fill('Position suchen', 'Lärchendielen');
  await expect(page.locator('.gaeb-line')).toHaveCount(1);
  await expect(page.getByText('Deck & Abschluss', { exact: true })).toBeVisible();
  await expect(page.getByText('30,125 m²', { exact: true })).toBeVisible();
  await click('Als Entwurf übernehmen');
  await click('Aufmaß ändern');
  await fill('Menge für 01.02.0010.A', '31,6251');
  await fill('Änderungsgrund', 'Aufmaß nach Begehung');
  await expect(button(page, 'Neuen Stand speichern')).toBeDisabled();
  await fill('Menge für 01.02.0010.A', '31,625');
  await click('Neuen Stand speichern');
  await click('Vorheriger Stand');
  await expect(page.getByText('30,125 m²', { exact: true })).toBeVisible();
  await expect(button(page, 'Ins Angebot übernehmen')).toHaveCount(0);
  await click('Nächster Stand');
  await expect(page.getByText('31,625 m²', { exact: true })).toBeVisible();
  await audit(page);
  const pending = page.waitForEvent('download');
  await click('X81 herunterladen');
  const file = await pending;
  expect(file.suggestedFilename()).toMatch(/-2\.x81$/);
  const exported = readFileSync(await file.path(), 'utf8');
  expect(exported).toContain('<DP>81</DP>');
  expect(exported).toContain('<Qty>31.625</Qty>');
  await click('Alle Verzeichnisse');
  await click('Holzterrasse am Lesegarten');
  await click('Ins Angebot übernehmen');
  await expect(input(page, 'Menge').nth(2)).toHaveValue('31,625');
  await expect(input(page, 'Einheit').nth(2)).toHaveValue('m²');
  await expect(input(page, 'Bezeichnung').nth(2)).toHaveValue(/01\.02\.0010\.A.*Lärchendielen.*Fugen/);
  await expect(input(page, 'Einzelpreis netto')).toHaveCount(4);
  await expect(input(page, 'Einzelpreis netto').first()).toHaveValue('');
  await expect(input(page, 'Titel auf Deutsch')).toHaveValue('Holzterrasse am Lesegarten');
  await page.getByRole('combobox', { name: 'Angebot für', exact: true }).selectOption({ index: 1 });
  await fill('Angebotsdatum', '2026-03-04');
  await fill('Gültig bis', '2026-04-04');
  await page.getByRole('combobox', { name: 'Vorlage auf Deutsch', exact: true }).selectOption({ label: 'Inland · Stand 1' });
  await fill('Text auf Deutsch', 'Für den Lesegarten.');
  for (const price of await input(page, 'Einzelpreis netto').all()) await price.fill('2');
  await click('Entwurf speichern');
  await expect(button(page, 'Holzterrasse am Lesegarten · 204,75 EUR')).toBeVisible();
});

async function prepareQuotation(page: Page, current = false) {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  const tenant = await prepareQuoteWorkspace(page);
  await click('Angebot erstellen');
  await page.getByRole('combobox', { name: 'Angebot für', exact: true }).selectOption({ index: 1 });
  const day = (offset: number) => new Date(Date.now() + offset * 86400000).toISOString().slice(0, 10);
  await fill('Angebotsdatum', current ? day(-1) : '2026-03-04');
  await fill('Gültig bis', current ? day(14) : '2026-04-04');
  await page.getByRole('combobox', { name: 'Vorlage auf Deutsch', exact: true }).selectOption({ label: 'Inland · Stand 1' });
  await fill('Titel auf Deutsch', 'Installation im Keller');
  await fill('Text auf Deutsch', 'Für Ihre Anlage.');
  await input(page, 'Englische Ausgabe ergänzen').check();
  await page.getByRole('combobox', { name: 'Vorlage auf Englisch', exact: true }).selectOption({ label: 'International · Stand 1' });
  await fill('Titel auf Englisch', 'Basement installation');
  await fill('Text auf Englisch', 'For your system.');
  await fill('Variantenname', 'Basis');
  await fill('Variantenname auf Englisch', 'Standard');
  await fill('Bezeichnung', 'Montage');
  await fill('Bezeichnung auf Englisch', 'Fitting');
  await fill('Menge', '2');
  await fill('Einzelpreis netto', '120,50');
  await click('Position ergänzen');
  const option = page.getByRole('group', { name: 'Position 2' });
  await option.getByRole('combobox', { name: 'Positionsart' }).selectOption('optional');
  await option.getByLabel('Bezeichnung', { exact: true }).fill('Prüfung');
  await option.getByLabel('Bezeichnung auf Englisch').fill('Testing');
  await option.getByLabel('Einzelpreis netto').fill('45');
  await click('Variante 1 kopieren');
  await input(page, 'Variantenname').nth(1).fill('Erweitert');
  await input(page, 'Variantenname auf Englisch').nth(1).fill('Extended');
  await input(page, 'In die Auswahl aufnehmen').nth(1).check();
  await click('Entwurf speichern');
  await expect(button(page, 'Basis · 241,00 EUR')).toBeVisible();
  await expect(button(page, 'Erweitert · 286,00 EUR')).toBeVisible();
  return tenant;
}

async function releaseOffer(page: Page, customer: Page) {
  const person = await preparePortal(page, customer);
  const tenant = await prepareQuotation(page, true);
  await button(page, 'Freigabe und Annahme').click();
  await input(page, 'Konto-ID des Kunden').fill(person);
  const recipient = page.getByRole('checkbox', { name: /Das Konto gehört/ });
  await recipient.check();
  await page.getByRole('combobox', { name: 'Sprache des Angebots', exact: true }).selectOption('en');
  await expect(recipient).not.toBeChecked();
  await page.getByRole('combobox', { name: 'Sprache des Angebots', exact: true }).selectOption('de');
  await input(page, 'Freigabegrund (intern)').fill('Mit Bauleitung abgestimmt');
  await recipient.check();
  await audit(page);
  await button(page, 'Im Portal freigeben').click();
  await expect(button(page, 'Freigabe zurückziehen')).toBeVisible();
  return tenant;
}

test('withdraws a released offer from the list without opening its full text after migration', async ({ page, browser }) => {
  const customer = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  try {
    const tenant = await releaseOffer(page, customer);
    await button(page, 'Zum Angebot').click();
    await button(page, 'Zur Angebotsliste').click();
    await page.getByRole('button', { name: /Freigabe verwalten für Installation im Keller/ }).click();
    await expect(page.getByText('Für Ihre Anlage.', { exact: false })).toHaveCount(0);
    await button(page, 'Freigabe zurückziehen').click();
    await input(page, 'Grund der Rücknahme').fill('Position fehlt');
    await button(page, 'Rücknahme bestätigen').click();
    await expect(page.getByText('Position fehlt', { exact: true })).toBeVisible();
    await audit(page);
    await navigate(customer, 'Kundenportal');
    await button(customer, 'Meine Angebote').click();
    await input(customer, 'Mandanten-ID des Betriebs').fill(tenant);
    await button(customer, 'Meine Angebote anzeigen').click();
    await expect(customer.getByText('Für dieses Konto liegen keine freigegebenen Angebote vor.')).toBeVisible();
  } finally { await customer.close(); }
});

test('releases the current offer and proves the precise variant chosen in the portal after migration', async ({ page, browser }) => {
  const customer = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  try {
    const tenant = await releaseOffer(page, customer);
    await navigate(customer, 'Kundenportal');
    await button(customer, 'Meine Angebote').click();
    await input(customer, 'Mandanten-ID des Betriebs').fill(tenant);
    await button(customer, 'Meine Angebote anzeigen').click();
    await button(customer, 'Installation im Keller').click();
    await expect(customer.getByText('Mit Bauleitung abgestimmt')).toHaveCount(0);
    const name = input(customer, 'Vor- und Nachname');
    const consent = customer.getByRole('checkbox', { name: /Ich nehme das Angebot/ });
    await name.fill('Maren Groß');
    await consent.check();
    await customer.getByRole('radio', { name: /Erweitert/ }).check();
    await expect(consent).not.toBeChecked();
    await expect(name).toHaveValue('');
    await expect(consent).toHaveAccessibleName(/Stand 1.*Erweitert.*286,00 EUR netto/);
    await audit(customer);
    await name.fill('Maren Groß');
    await consent.press('Space');
    await button(customer, 'Angebot verbindlich annehmen').press('Enter');
    await expect(customer.locator('#quote-receipt')).toBeFocused();
    await expect(customer.getByText('Maren Groß', { exact: true })).toBeVisible();
    await expect(customer.getByRole('img', { name: 'Gespeicherte Unterschrift' })).toHaveCount(0);
    await customer.getByText('Konto, Fassung und Prüfsumme').click();
    await audit(customer);
    const pdf = customer.waitForEvent('download');
    await button(customer, 'Annahmenachweis als PDF').click();
    const file = await pdf;
    expect(file.suggestedFilename()).toMatch(/^Annahme-.*-1\.pdf$/);
    expect(await file.failure()).toBeNull();
    await button(customer, 'Zurück zu meinen Angeboten').click();
    await expect(customer.getByText('Angenommen', { exact: true })).toBeVisible();
    await button(customer, 'Installation im Keller').click();
    await expect(customer.locator('#quote-receipt')).toBeVisible();
    await expect(button(customer, 'Angebot verbindlich annehmen')).toHaveCount(0);
    await button(page, 'Status aktualisieren').click();
    await button(page, 'Annahmenachweis öffnen').click();
    await expect(page.getByText('Maren Groß', { exact: true })).toBeVisible();
    await expect(page.getByText(/Ich nehme das Angebot.*Erweitert.*286,00 EUR/)).toBeVisible();
    await audit(page);
    await convertEarlierOffer(page);
    await navigate(customer, 'Abmelden');
  } finally { await customer.close(); }
});

async function convertEarlierOffer(page: Page) {
  const click = (name: string) => button(page, name).click();
  await click('Zur Freigabe');
  await click('Zum Angebot');
  await click('Versionsverlauf');
  await click('Internen Folgeentwurf anlegen');
  await input(page, 'Änderungsgrund (intern)').fill('Mehraufwand prüfen');
  await input(page, 'Einzelpreis netto (EUR)').last().fill('60');
  await click('Neue Fassung speichern');
  await expect(button(page, 'Erweitert · 301,00 EUR')).toBeVisible();
  await click('Freigabe und Annahme');
  await expect(page.getByText(/Angenommen wurde Stand 1/)).toBeVisible();
  await expect(button(page, 'Im Portal freigeben')).toHaveCount(0);
  await click('Zum Angebot');
  await click('Angenommenen Stand 1 öffnen');
  await expect(button(page, 'Erweitert · 286,00 EUR')).toBeVisible();
  await click('Freigabe und Annahme');
  await click('Auftrag prüfen');
  await expect(page.locator('#agreed-order')).toBeFocused();
  await expect(page.getByText('286,00 EUR netto', { exact: true })).toBeVisible();
  await expect(page.getByText('Maren Groß')).toHaveCount(0);
  await expect(page.getByText('Erweitert', { exact: true })).toBeVisible();
  await audit(page);
  await button(page, 'Auftrag anlegen').press('Enter');
  await expect(page.locator('#agreed-order')).toHaveText('Auftrag AU-000001');
  await expect(button(page, 'Auftrag anlegen')).toHaveCount(0);
  await click('Zur Freigabe');
  await click('Auftrag prüfen');
  await expect(page.locator('#agreed-order')).toHaveText('Auftrag AU-000001');
  await expect(button(page, 'Auftrag anlegen')).toHaveCount(0);
  await navigate(page, 'Kundenstamm');
  await click('Bauverein Hafen');
  await click('Aktivitäten und Vertrieb');
  await click('AU-000001 · Installation im Keller');
  await click('Auftragsgrundlage öffnen');
  await expect(page.locator('#order-source')).toHaveText('Angebot · Stand 1');
  await expect(page.getByText('286,00 EUR netto', { exact: true })).toBeVisible();
  await page.getByText('Verknüpfungen und Prüfsumme').click();
  await audit(page);
  await click('Zum Vorgang');
  await expect(page.locator('#activity-original')).toHaveText('Auftrag AU-000001');
}

test('compares saved quote variants and downloads localized company documents after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  await prepareQuotation(page);
  await input(page, 'Position 2 wählen').check();
  await click('Auswahl berechnen');
  await expect(page.getByText('Vorschau netto 286,00 EUR')).toBeVisible();
  await expect(button(page, 'PDF auf Deutsch')).toHaveCount(0);
  await click('Gespeicherte Auswahl');
  await audit(page);
  for (const [name, suffix] of [['Deutsch', 'de'], ['Englisch', 'en']]) {
    const pending = page.waitForEvent('download');
    await click('PDF auf ' + name);
    const file = await pending;
    expect(file.suggestedFilename()).toContain('-1-' + suffix + '.pdf');
    expect(readFileSync(await file.path()).subarray(0, 5).toString()).toBe('%PDF-');
  }
  await click('Zur Angebotsliste');
  await click('Installation im Keller');
  await click('Erweitert · 286,00 EUR');
  await expect(input(page, 'Position 2 wählen')).toBeChecked();
});

test('creates a new quote revision, compares changes and opens the previous PDF after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  await prepareQuotation(page);
  await click('Versionsverlauf');
  await click('Neue Fassung');
  await input(page, 'Änderungsgrund (intern)').fill('Prüfung ergänzt');
  await input(page, 'Gültig bis').fill('2026-04-30');
  await input(page, 'Einzelpreis netto (EUR)').first().fill('125,50');
  await input(page, 'In neuer Fassung enthalten').first().check();
  await click('Datum und Vorlagen neu wählen');
  await input(page, 'Neues Angebotsdatum').fill('2026-03-10');
  await page.getByRole('combobox', { name: 'Vorlage auf Deutsch', exact: true }).selectOption({ label: 'Inland · Stand 1' });
  await input(page, 'Titel auf Deutsch').fill('Installation und Prüfung');
  await input(page, 'Text auf Deutsch').fill('Mit Abschlussprüfung.');
  await page.getByRole('combobox', { name: 'Vorlage auf Englisch', exact: true }).selectOption({ label: 'International · Stand 1' });
  await input(page, 'Titel auf Englisch').fill('Installation and testing');
  await input(page, 'Text auf Englisch').fill('With final inspection.');
  await audit(page);
  await click('Neue Fassung speichern');
  await expect(button(page, 'Basis · 296,00 EUR')).toBeVisible();
  await expect(input(page, 'Position 2 wählen')).toBeChecked();
  const next = page.waitForEvent('download');
  await click('PDF auf Englisch');
  expect((await next).suggestedFilename()).toContain('-2-en.pdf');
  await click('Zur Angebotsliste');
  await expect(button(page, 'Installation im Keller')).toHaveCount(0);
  await click('Installation und Prüfung');
  await click('Versionsverlauf');
  await expect(page.getByText('Stand 2 · Prüfung ergänzt')).toBeVisible();
  await click('Mit Stand 1 vergleichen');
  await expect(page.getByRole('heading', { name: 'Stand 1 → Stand 2' })).toBeFocused();
  await expect(page.getByText('Basis · 241,00 → 296,00 EUR')).toBeVisible();
  await expect(page.getByText('Erweitert · 286,00 → 286,00 EUR')).toBeVisible();
  await expect(page.getByText('Netto +55,00 EUR', { exact: true })).toBeVisible();
  await expect(page.getByText('Netto unverändert', { exact: true })).toBeVisible();
  await page.getByText('Deutsch · Dokumentänderungen').click();
  await expect(page.getByText('Für Ihre Anlage.')).toBeVisible();
  await expect(button(page, 'Mit Stand 1 vergleichen')).toBeInViewport({ ratio: 1 });
  await audit(page);
  await click('Stand 1 öffnen');
  await expect(button(page, 'Neue Fassung')).toHaveCount(0);
  await expect(button(page, 'Basis · 241,00 EUR')).toBeVisible();
  await expect(input(page, 'Position 2 wählen')).not.toBeChecked();
  const original = page.waitForEvent('download');
  await click('PDF auf Deutsch');
  expect((await original).suggestedFilename()).toContain('-1-de.pdf');
  await click('Stand 2 öffnen');
  await expect(button(page, 'Neue Fassung')).toBeVisible();
  await expect(button(page, 'Basis · 296,00 EUR')).toBeVisible();
  await navigate(page, 'Übersicht');
  await expect(button(page, 'Installation und Prüfung')).toBeVisible();
  await expect(button(page, 'Installation im Keller')).toHaveCount(0);
  await click('30 Tage');
  await click('Werte als Tabelle anzeigen');
  const values = page.getByRole('table', { name: 'Anzahl der Angebote im Zeitvergleich' });
  await expect(values.getByRole('row')).toHaveCount(7);
  await click('Übersicht aktualisieren');
  await expect(button(page, '30 Tage')).toHaveAttribute('aria-pressed', 'true');
  await expect(values).toBeVisible();
  await click('7 Tage');
  await expect(values.getByRole('row')).toHaveCount(8);
  await audit(page);
  await click('Diagramm anzeigen');
  await click('6 Monate');
  await audit(page);
  await click('Installation und Prüfung');
  await expect(button(page, 'Basis · 296,00 EUR')).toBeVisible();
});

async function prepareProject(page: Page, name: string) {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  const choose = (name: string) => page.getByRole('combobox', { name, exact: true }).selectOption({ index: 1 });
  await connect(page);
  await start(page, name);
  await click('Zurück zum Kunden');
  await click('Immobilien');
  await click('Immobilie anlegen');
  await fill('Objektnummer', 'BO-104');
  await fill('Objektname', 'Hafenhalle');
  await click('Immobilie speichern');
  await expect(page.getByRole('heading', { name: 'Hafenhalle' })).toBeVisible();
  await navigate(page, 'Projekte & Aufträge');
  await click('Aufträge');
  await click('Neuer Auftrag');
  await click('Suchen');
  await click(name);
  await fill('Auftragstitel', 'Leitungssatz');
  await click('Auftrag speichern');
  await expect(button(page, 'Bestätigung öffnen für AU-000001')).toBeVisible();
  await click('Projekte');
  await click('Neues Projekt');
  await fill('Kundenname oder Nummer', 'K-10');
  await click('Suchen');
  await click(name);
  await fill('Projektnummer', 'BAU-001');
  await fill('Projektname', 'Hallenausbau');
  await click('Projekt speichern');
  await expect(page.locator('#project-file')).toHaveText('Hallenausbau');
  await click('Leitung bestimmen');
  await choose('Projektleitung');
  await click('Projektleitung speichern');
  await click('Teilauftrag zuordnen');
  await choose('Auftrag');
  await choose('Zuständig für den Teilauftrag');
  await click('Teilauftrag speichern');
  await click('Baustelle hinzufügen');
  await choose('Immobilie');
  await click('Baustelle speichern');
  await click('Arbeitspaket planen');
  await fill('Arbeitspaket', 'Rohinstallation');
  await fill('Gewerk', 'Sanitär');
  await choose('Teilauftrag');
  await choose('Baustelle');
  await choose('Verantwortlich');
  await fill('Beginn', '2027-01-04');
  await fill('Ende', '2027-03-26');
}

test('records a partial handover and reports a defect with a mobile photo after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  const combo = (name: string) => page.getByRole('combobox', { name, exact: true });
  const choose = (name: string) => combo(name).selectOption({ index: 1 });
  await prepareProject(page, 'Holzhaus');
  await input(page, 'Arbeitspaket erledigt').check();
  await click('Arbeitspaket speichern');
  await click('Abnahmen & Mängel');
  await click('Abnahme erfassen');
  await fill('Abnahmedatum', '2025-03-17');
  await fill('Abgenommene Leistung', 'Rohinstallation im Erdgeschoss');
  await fill('Vorbehalte (optional)', 'Rosette am Anschluss nachziehen');
  await fill('Name der abnehmenden Person', 'Lara Muster');
  await input(page, 'Ich bestätige das Protokoll einschließlich aller Vorbehalte.').check();
  await click('Abnahme festhalten');
  await expect(page.getByText('Lara Muster')).toHaveCount(0);
  await click('Unterschrift ansehen');
  await expect(page.getByText('Lara Muster')).toBeVisible();
  await click('Unterschrift ausblenden');
  await click('Gewährleistung ansehen');
  await expect(page.getByText('Grundlage offen', { exact: true })).toBeVisible();
  await fill('Grundlage und Fundstelle', 'Werkvertrag Nr. 14');
  await expect(input(page, 'Fristbeginn')).toHaveValue('2025-03-17');
  await fill('Fristende', '2025-03-17');
  await fill('Begründung', 'Vereinbarung geprüft');
  await click('Frist speichern');
  await expect(input(page, 'Fristende')).toHaveJSProperty('validationMessage', 'Das Fristende muss nach dem Fristbeginn liegen.');
  await fill('Fristende', '2028-03-17');
  await click('Frist speichern');
  await expect(page.getByText('17.03.2025 bis 17.03.2028')).toBeVisible();
  await page.getByRole('button', { name: /^Mängel / }).click();
  await click('Mangel erfassen');
  await click('Hafenhalle · Rohinstallation');
  await fill('Genauer Ort', 'Flur EG');
  await fill('Mangelbeschreibung', 'Rosette sitzt locker');
  await choose('Verantwortlich');
  await fill('Beheben bis', '2080-08-03');
  await audit(page);
  await expect(button(page, 'Mangel speichern')).toBeDisabled();
  const jpeg = await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = 1600;
    canvas.height = 800;
    const context = canvas.getContext('2d')!;
    context.fillStyle = '#ddd';
    context.fillRect(0, 0, canvas.width, canvas.height);
    context.fillStyle = '#333';
    context.font = '48px sans-serif';
    context.fillText('TESTBILD FLUR EG', 50, 80);
    return canvas.toDataURL('image/jpeg').split(',')[1];
  });
  const photo = input(page, 'Foto auswählen');
  await photo.setInputFiles({ name: 'Flur.jpg', mimeType: 'image/jpeg', buffer: Buffer.from('ungültiges Foto') });
  await expect(page.getByText(/Bitte wählen Sie ein lesbares PNG/)).toBeVisible();
  await expect(button(page, 'Mangel speichern')).toBeDisabled();
  await photo.setInputFiles({ name: 'Flur.jpg', mimeType: 'image/jpeg', buffer: Buffer.from(jpeg, 'base64') });
  await expect(page.getByRole('img', { name: 'Vorschau des ausgewählten Bildes' })).toHaveJSProperty('naturalWidth', 1200);
  await click('Foto prüfen und ablegen');
  await expect(button(page, 'Mangel speichern')).toBeEnabled();
  await click('Mangel speichern');
  await expect(page.locator('#defect')).toHaveText('Rosette sitzt locker');
  await click('Foto ansehen · Version 1');
  await expect(page.getByRole('img', { name: /Fotobeleg/ })).toHaveJSProperty('naturalHeight', 600);
  await audit(page);
  await click('Behebung melden');
  await fill('Ausgeführte Arbeiten', 'Rosette neu befestigt');
  await click('Behebung melden');
  await expect(page.getByText('Prüfung ausstehend', { exact: true })).toBeVisible();
  await expect(button(page, 'Behebung prüfen')).toHaveCount(0);
  await click('Akte aktualisieren');
  await page.getByRole('button', { name: /^Mängel / }).click();
  await combo('Bearbeitungsstand').selectOption('reported');
  await click('Rosette sitzt locker');
  await expect(page.getByText('Rosette neu befestigt')).toBeVisible();
  await audit(page);
});

test('schedules a project with an automatic order and switches to mobile figures after migration', async ({ page }) => {
  const click = (name: string) => button(page, name).click();
  const fill = (name: string, value: string) => input(page, name).fill(value);
  const combo = (name: string) => page.getByRole('combobox', { name, exact: true });
  const choose = (name: string) => combo(name).selectOption({ index: 1 });
  await prepareProject(page, 'Küstenwerk');
  await click('Arbeitspaket speichern');
  await expect(button(page, 'Rohinstallation')).toBeVisible();
  await expect(page.getByText('04.01.2027 – 26.03.2027', { exact: true })).toBeVisible();
  await audit(page);
  await combo('Projektbereich').selectOption('schedule');
  await click('Phase anlegen');
  await fill('Phasenname', 'Sanitär');
  await click('Phase speichern');
  await click('Vorgang planen');
  await combo('Vorgangsart').selectOption('checklist');
  await fill('Bezeichnung', 'Druckprobe');
  await choose('Verantwortlich');
  await fill('Dauer in Kalendertagen', '3');
  await click('Prüfpunkt hinzufügen');
  await fill('Prüfpunkt 1', 'Manometer ablesen');
  await input(page, 'Vorgang erledigt').check();
  await expect(button(page, 'Vorgang speichern')).toBeDisabled();
  await audit(page);
  await input(page, 'Vorgang erledigt').uncheck();
  await click('Vorgang speichern');
  await click('Vorgang planen');
  await combo('Vorgangsart').selectOption('milestone');
  await fill('Bezeichnung', 'Übergabe');
  await choose('Verantwortlich');
  await input(page, 'Druckprobe · bis 06.01.2027').check();
  await click('Vorgang speichern');
  const chart = page.getByRole('group', { name: 'Gantt-Diagramm' });
  await expect(chart.getByRole('button')).toHaveCount(2);
  await chart.getByRole('button', { name: /Übergabe/ }).click();
  await click('Vertragsfrist festlegen');
  await expect(input(page, 'Vertragstermin')).toHaveValue('2027-01-07');
  await fill('Vertrag oder Nachtrag', 'Bauvertrag H-5');
  await fill('Begründung', 'Halle gemeinsam übergeben');
  await click('Vertragsfrist speichern');
  await expect(page.getByText('07.01.2027 · Bauvertrag H-5')).toBeVisible();
  await click('Zum Terminplan');
  await chart.getByRole('button', { name: /Druckprobe/ }).click();
  await click('Verzögerung erfassen');
  await fill('Festgestellt am', '2027-01-04');
  await fill('Zusätzliche Kalendertage', '2');
  await fill('Ursache', 'Lieferung später als vereinbart');
  await click('Verzögerung speichern');
  await expect(page.getByText('Ende zuvor 06.01.2027 · danach 08.01.2027')).toBeVisible();
  await click('Zum Terminplan');
  await expect(page.getByText('2 Tage später', { exact: true })).toBeVisible();
  const deadlines = page.getByRole('table', { name: 'Vertragstermin und Prognose' });
  await expect(deadlines.getByText('07.01.2027', { exact: true })).toBeVisible();
  await expect(deadlines.getByText('09.01.2027', { exact: true })).toBeVisible();
  await deadlines.scrollIntoViewIfNeeded();
  expect(await page.evaluate(() => document.documentElement.scrollHeight - window.innerHeight)).toBe(0);
  await expect(page.getByRole('switch', { name: 'Dunkelmodus' })).toBeInViewport();
  await audit(page);
  await combo('Projektbereich').selectOption('values');
  await click('Wert erfassen');
  await choose('Arbeitspaket');
  await combo('Wertart').selectOption('plan');
  await fill('Stunden', '12,5');
  await fill('Quellbeleg mit Position', 'Kalkulation Nord / 1');
  await click('Wert speichern');
  await expect(page.getByText('Kalkulation Nord / 1', { exact: true })).toBeVisible();
  await expect(page.getByRole('table').getByText('12,5 Std.')).toBeVisible();
  await audit(page);
  await combo('Projektbereich').selectOption('finish');
  await expect(button(page, 'Projekt abschließen')).toBeDisabled();
  await combo('Projektbereich').selectOption('plan');
  await choose('Baustellenansicht');
  await expect(page.getByText(/Für die gesamte Planung/)).toBeVisible();
  await expect(page.getByText('Rohinstallation', { exact: true })).toBeVisible();
  const theme = page.getByRole('switch', { name: 'Dunkelmodus' });
  const initialMode = await theme.isChecked();
  await theme.click();
  try {
    await expect(theme).toBeChecked({ checked: !initialMode });
    await expect(theme).toBeEnabled();
    await audit(page);
  } finally {
    if (await theme.isChecked() !== initialMode) await theme.click();
    await expect(theme).toBeChecked({ checked: initialMode });
    await expect(theme).toBeEnabled();
  }
});
