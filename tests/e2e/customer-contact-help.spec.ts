import { expect, test } from '@playwright/test';
import { navigate } from './navigation';
import { checkPlanning } from './planning';

test.use({ hasTouch: true, viewport: { width: 320, height: 720 } });

test('contact help preserves the customer draft and both links without requests (mock API)', async ({ page }) => {
  const tenant = { id: 'fixture', name: 'Testbetrieb', canManage: false, members: ['user'], revision: 1 };
  const customer = { id: 'customer', name: 'Testkunde', number: 'K-1', kind: 'business', archived: false, revision: 1 };
  const rights = { editCustomers: true, readContacts: true, editContacts: true, activity: {}, properties: { read: false } };
  const contacts = ['Kontakt A', 'Kontakt B'].map((name, i) => ({ id: String(i), name, revision: 1 }));
  const responses = new Map<string, unknown>([
    ['GET /tenants', { userId: 'user', tenantIds: [tenant.id] }],
    ['GET /users/me', { account: { id: 'user', displayName: 'Test' }, theme: 'light', density: 'standard' }],
    ['GET /tenants/choices', { items: [tenant], next: null }], ['GET /tenants/fixture', tenant],
    ['GET /workspace', { customers: true }],
    ['GET /crm/customers/summary', [{ kind: customer.kind, count: 1 }]],
    ['POST /crm/customers/search', { items: [customer], next: null, rights }],
    ['GET /crm/customers/customer', { customer, contacts, rights, canConsolidate: false }],
    ['GET /crm/number-series/customer', { kind: 'customer', mode: 'manual' }]
  ]);
  await page.route('**/api/v1/**', route => {
    const request = route.request();
    const path = new URL(request.url()).pathname.replace(/^\/api\/v1(\/tenants\/fixture(?=\/))?/, '');
    const key = request.method() + ' ' + path;
    return responses.has(key) ? route.fulfill({ json: responses.get(key) }) : route.fulfill({ status: 403 });
  });

  const button = (name: string) => page.getByRole('button', { name, exact: true });
  await page.goto('/mandanten');
  await page.getByLabel('Lokaler Zugang').fill('synthetic-ui-only');
  await button('Verbinden').click();
  await page.getByLabel('Aktiver Mandant').selectOption(tenant.id);
  await navigate(page, 'Kundenstamm');
  await button(customer.name).click();
  await button('Kunde bearbeiten').click();
  const name = page.getByLabel('Kundenname', { exact: true });
  await name.fill('Geänderter Entwurf');
  const form = page.locator('form').filter({ has: name });
  const draft = () => form.evaluate(el => Array.from(new FormData(el as HTMLFormElement).entries()));
  const before = await draft();
  const calls: string[] = [];
  page.on('request', request => calls.push(request.method() + ' ' + request.url()));
  const help = button('Hilfe: Zuordnung lösen');
  await expect(help).toHaveAttribute('aria-expanded', 'false');
  await page.keyboard.press('Tab');
  await expect(help).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(help).toHaveAttribute('aria-expanded', 'true');
  await expect(help).toHaveAccessibleDescription('Zuordnung lösen: Der Kontakt bleibt erhalten. Erst mit ‚Kunde speichern‘ wird die Verbindung zu diesem Kunden entfernt.');
  await page.keyboard.press('Escape');
  await expect(help).toBeFocused();
  await expect(help).toHaveAttribute('aria-expanded', 'false');
  await help.tap();
  await expect(page.getByText(/Der Kontakt bleibt erhalten/)).toBeVisible();
  await checkPlanning(page);
  await help.tap();
  await expect(help).toHaveAttribute('aria-expanded', 'false');
  expect(await draft()).toEqual(before);
  await expect(button('Zuordnung lösen')).toHaveCount(2);
  expect(calls).toEqual([]);
});
