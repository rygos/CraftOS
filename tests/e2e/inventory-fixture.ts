import { expect, type Page } from '@playwright/test';
import { navigate } from './navigation';

export async function registerValveSupplier(page: Page) {
  const button = (name: string) => page.getByRole('button', { name, exact: true });
  const click = (name: string) => button(name).click();
  const fill = (name: string, value: string) => page.getByLabel(name, { exact: true }).fill(value);
  await navigate(page, 'Lieferanten');
  await click('Lieferant anlegen');
  await fill('Lieferantennummer', 'GH');
  await fill('Firmenname', 'Küstenwerk');
  await fill('Straße und Hausnummer', 'Am Steg 5');
  await fill('Postleitzahl', '24103');
  await fill('Ort', 'Kiel');
  await click('Speichern');
  await expect(page.getByRole('heading', { name: 'Küstenwerk' })).toBeVisible();
  await navigate(page, 'Artikelstamm');
  await click('Artikel anlegen');
  await click('Hersteller anlegen');
  await fill('Herstellerkürzel', 'FE');
  await fill('Herstellername', 'Feinwerk');
  await click('Hersteller speichern');
  await click('Artikelgruppe anlegen');
  await fill('Gruppenkürzel', 'G1');
  await fill('Gruppenname', 'Ventile');
  await click('Artikelgruppe speichern');
  await fill('Interne Artikelnummer', 'V1');
  await fill('Artikelbezeichnung', 'Eckventil');
  await fill('Herstellerartikelnummer', '001');
  await fill('Lieferantenkürzel', 'GH');
  await fill('Lieferantenartikelnummer', '0017');
  await click('Artikel speichern');
  await expect(button('Zur Artikelliste')).toBeVisible();
}
