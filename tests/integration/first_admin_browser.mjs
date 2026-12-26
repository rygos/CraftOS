import { randomBytes } from 'node:crypto';
import { runBrowser } from './identity_browser.mjs';

await runBrowser(async ({ options, page, routes, field, button, origin, step, totp }) => {
  const { code, handle } = options;
  const password = randomBytes(32).toString('base64url');
  step('activation');
  await page.goto(origin + '/mandanten');
  await button('Konto aktivieren').click();
  await field('Aktivierungscode').fill(code);
  await field('Neues Passwort').fill(password);
  await field('Gerätename').fill('Browserprüfung');
  await button('Aktivieren und anmelden').click();
  step('enrollment');
  await field('Aktuelles Passwort').fill(password);
  if (await field('Lokaler Zugang').count() || await page.getByTestId('account-id').count()) throw Error();
  await button('Schlüssel anzeigen').click();
  const key = await field('Einrichtungsschlüssel').inputValue();
  const remaining = 30000 - Date.now() % 30000;
  if (remaining < 2500) await new Promise(resolve => setTimeout(resolve, remaining + 50));
  await field('App-Code').fill(totp(key, -1));
  await button('App bestätigen').click();
  step('confirmation');
  const recovery = await field('Wiederherstellungscode').inputValue();
  if (!/^rc_[0-9a-f]{64}$/.test(recovery) ||
      routes.some(path => !/^\/api\/v1\/(?:auth\/activate|factors\/totp\/(?:start|enable))$/.test(path))) throw Error();
  await button('Anzeige schließen').click();
  step('signin');
  await field('Benutzername').fill(handle);
  await field('Passwort').fill(password);
  await field('Gerätename').fill('Browserprüfung');
  await field('App-Code (falls eingerichtet)').fill(totp(key, 0));
  await button('Anmelden').click();
  await page.getByTestId('account-id').waitFor();
  if (await field('Wiederherstellungscode').count() || await field('Einrichtungsschlüssel').count()) throw Error();
});
