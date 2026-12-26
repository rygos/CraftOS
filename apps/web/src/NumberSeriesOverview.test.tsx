import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { internalPreview, NumberSeriesOverview, numberTypes } from './NumberSeriesOverview';
import type { CompanySetup } from './CompanySettingsPanel';
import type { Access } from './workspace';

const view: CompanySetup = { companyId: 'company', revision: 1,
  modules: [{ code: 'M36', licensed: true, enabled: true }], profiles: [],
  letterheads: [{ id: 'letterhead', lines: 'Beispiel' }], series: [{ id: 'series', edition: 1, prefix: 'TEST', next: 7,
    letterheadId: 'letterhead', profile: 'profile' }] };
const controls = { company: { id: 'company', name: 'Beispiel' }, busy: false,
  api: async () => { throw Error('Keine automatische Anfrage'); }, run: async () => {} };

test('current internal receipt preview is exact and never pretends an exhausted number can be allocated', () => {
  expect(internalPreview('TEST', 7)).toBe('TEST-000007');
  expect(internalPreview('TEST', 123456789)).toBe('TEST-123456789');
  expect(internalPreview('TEST', 1000000000)).toBe('Kein vergebbarer Zählerstand');
  expect(internalPreview('TEST', 1.5)).toBe('Kein vergebbarer Zählerstand');
});

test('an authorized settings overview distinguishes real business categories and no invented controls', () => {
  const html = renderToStaticMarkup(<NumberSeriesOverview {...controls} view={view} access={{ orders: true } as Access} />);
  expect(html).toContain('TEST-000007');
  expect(html).toContain('href="#series"');
  expect(html).toContain('Auftragsnummernkreis öffnen');
  expect(html).toContain('Keine Ausgangsrechnungen.');
  expect(html).toContain('Keine');
  expect(html).not.toContain('Nummernkreis speichern');
  expect(html).not.toContain('<input');
  expect(new Set(numberTypes.map(row => row.title)).size).toBe(numberTypes.length);
  expect(numberTypes.find(row => row.title === 'Personalnummern')?.scope).toBe('Mandant');
  expect(numberTypes.find(row => row.title === 'Projekte')?.scope).toBe('Gesellschaft');
});

test('unlicensed M36 and absent Projects access do not expose live series data or controls', () => {
  const html = renderToStaticMarkup(<NumberSeriesOverview {...controls} view={{ ...view,
    modules: [{ code: 'M36', licensed: false, enabled: false }] }} />);
  expect(html).not.toContain('TEST-000007');
  expect(html).not.toContain('href="#series"');
  expect(html).not.toContain('Auftragsnummernkreis öffnen');
  expect(html).toContain('Kein Zugriff über diese Übersicht');
  expect(html).toContain('Fachzugriff nicht vorhanden');
});

test('central links follow the individual read gates and only implemented series can be opened', () => {
  const render = (rights: Partial<Access>) => renderToStaticMarkup(
    <NumberSeriesOverview {...controls} view={view} access={rights as Access} />);
  const catalog = render({ catalog: true });
  expect(catalog).toContain('Katalognummern öffnen');
  expect(catalog).toContain('Baugruppennummernkreis öffnen');
  expect(catalog).not.toContain('Projektnummernkreis öffnen');
  expect(catalog.match(/<button/g)).toHaveLength(2);
  for (const title of ['Artikel', 'Hersteller', 'Artikelgruppen']) {
    expect(numberTypes.find(row => row.title === title)).toMatchObject({
      scope: 'Mandant', status: 'Manuell / automatisch konfigurierbar'
    });
  }
  expect(render({ projects: true })).not.toContain('Projektnummernkreis öffnen');
  const projects = render({ customers: true, projects: true });
  expect(projects).toContain('Projektnummernkreis öffnen');
  expect(projects).not.toContain('Auftragsnummernkreis öffnen');
  expect(projects).not.toContain('Katalognummern öffnen');
  expect(projects).toContain('noch nicht konfigurierbar');
});

test('a mismatched company cannot show an earlier configuration or start a request', () => {
  const html = renderToStaticMarkup(<NumberSeriesOverview {...controls} view={view}
    company={{ id: 'other', name: 'Andere' }} access={{ customers: true, projects: true, catalog: true } as Access} />);
  expect(html).toBe('');
});
