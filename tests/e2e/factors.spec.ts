import { navigate } from './navigation';
import { expect, test, type Page } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { randomBytes } from 'node:crypto';

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });
const field = (page: Page, name: string) => page.getByLabel(name, { exact: true });

test('registers, uses and retires a verified discoverable passkey after migration', async ({ page }) => {
  const directory = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!directory) throw new Error('Expected development accounts');
  const password = randomBytes(28).toString('base64url');
  const session = await page.context().newCDPSession(page);
  await session.send('WebAuthn.enable');
  await session.send('WebAuthn.addVirtualAuthenticator', { options: {
    protocol: 'ctap2', transport: 'internal', hasResidentKey: true, hasUserVerification: true,
    isUserVerified: true, automaticPresenceSimulation: true
  } });
  try {
    await page.goto('http://localhost:' + process.env.CRAFTOS_E2E_WEB_PORT + '/mandanten');
    await field(page, 'Lokaler Zugang').fill(readFileSync(join(directory, 'a'), 'utf8').trim());
    await button(page, 'Verbinden').click();
    await page.getByRole('button', { name: /^Mein Profil\b/ }).click();
    await button(page, 'Benutzerverwaltung').click();
    await button(page, 'Neuer Benutzer').click();
    await field(page, 'Benutzername').fill('web.passkey');
    await field(page, 'Anzeigename').fill('Büro Süd');
    await button(page, 'Benutzer speichern').click();
    await button(page, 'Aktivierungscode für web.passkey').click();
    const code = await field(page, 'Einmalcode').inputValue();
    await button(page, 'Anzeige schließen').click();
    await expect(field(page, 'Einmalcode')).toHaveCount(0);
    await navigate(page, 'Abmelden');
    await button(page, 'Konto aktivieren').click();
    await field(page, 'Aktivierungscode').fill(code);
    await field(page, 'Neues Passwort').fill(password);
    await field(page, 'Gerätename').fill('Büro');
    await button(page, 'Aktivieren und anmelden').click();
    await expect(page.getByTestId('account-id')).toBeVisible();
    const foreign = await page.request.post(new URL('/api/v1/auth/passkeys/start', page.url()).href,
      { headers: { Origin: 'https://other.invalid' } });
    expect(foreign.status()).toBe(403);
    const owner = await page.getByTestId('account-id').textContent();
    await navigate(page, 'Sicherheit');
    await button(page, 'Anmeldeverfahren verwalten').click();
    await button(page, 'Passkey hinzufügen').click();
    await field(page, 'Passkey-Name').fill('Diensttelefon');
    await field(page, 'Aktuelles Passwort').fill(password);
    await button(page, 'Passkey erstellen').click();
    await expect(button(page, 'Diensttelefon entfernen')).toBeVisible();
    await navigate(page, 'Abmelden');
    await button(page, 'Passkey verwenden').click();
    await field(page, 'Gerätename').fill('Tablet');
    const assertion = page.waitForRequest(request => request.url().endsWith('/auth/passkeys/finish'));
    await button(page, 'Mit Passkey anmelden').click();
    await expect(page.getByTestId('account-id')).toHaveText(owner!);
    const payload = (await assertion).postDataJSON();
    const status = await page.evaluate(async data => {
      const post = (body: object) => fetch('/api/v1/auth/passkeys/finish', {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body)
      });
      const replay = await post(data);
      const next = await fetch('/api/v1/auth/passkeys/start', { method: 'POST' });
      const { state } = await next.json();
      const different = await post({ ...data, state });
      const invalid = await post({ ...data, state, credential: {} });
      return [replay.status, different.status, invalid.status];
    }, payload);
    expect(status).toEqual([401, 401, 401]);
    await navigate(page, 'Sicherheit');
    await button(page, 'Anmeldeverfahren verwalten').click();
    await button(page, 'Diensttelefon entfernen').click();
    await field(page, 'Aktuelles Passwort').fill(password);
    await button(page, 'Passkey entfernen').click();
    await expect(button(page, 'Passkey hinzufügen')).toBeVisible();
    await expect(button(page, 'Diensttelefon entfernen')).toHaveCount(0);
    await navigate(page, 'Abmelden');
    await button(page, 'Passkey verwenden').click();
    await field(page, 'Gerätename').fill('Tablet');
    await button(page, 'Mit Passkey anmelden').click();
    await expect(page.getByRole('alert')).toContainText('ungültig');
    await expect(page.getByTestId('account-id')).toHaveCount(0);
  } finally { await session.detach(); }
});
