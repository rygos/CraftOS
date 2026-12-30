import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { Dashboard } from './Dashboard';
import type { Access } from './workspace';

const none: Access = {
  customers: false, pipeline: false, catalog: false, documents: false, staff: false, ownTimes: false,
  payrollPeriods: false, projectPeriods: false, calendar: false, board: false, resources: false,
  stock: false, purchases: false, suppliers: false, invoices: false, templates: false, costs: false,
  quotes: false, projects: false, orders: false, costSources: false
};

function render(rights: Partial<Access>, busy = false) {
  const tenant = { id: 'nord', name: 'Nord', revision: 1, members: [], canManage: true, canRename: true, canEditGroups: true };
  return renderToStaticMarkup(<Dashboard access={{ ...none, ...rights }} tenant={tenant} busy={busy}
    user="Test" open={() => {}} unavailable={() => {}} read={async () => { throw Error('Unexpected read'); }} />);
}

test('management and unrelated rights grant no shortcuts or sales panels', () => {
  for (const rights of [{}, { staff: true, resources: true, catalog: true, projectPeriods: true }]) {
    const html = render(rights);
    expect(html).toContain('Struktur anzeigen');
    expect(html).not.toMatch(/Schnellzugriff|dashboard-top|dashboard-middle|Übersicht wird geladen/);
  }
});

test.each([
  [{ orders: true }, 'Aufträge'], [{ projects: true }, 'Projektakten'],
  [{ projects: true, orders: true }, 'Projekte &amp; Aufträge'],
  [{ board: true }, 'Plantafel'], [{ ownTimes: true }, 'Eigene Zeiten'],
  [{ calendar: true }, 'Kalender'], [{ documents: true }, 'Dokumentablage']
] as const)('shows exactly one shortcut for %o', (rights, label) => {
  const nav = render(rights).match(/<nav [^>]*aria-label="Schnellzugriff".*?<\/nav>/s)?.[0];
  expect(nav).toContain(label);
  expect(nav?.match(/<button /g)).toHaveLength(1);
  expect(nav).not.toContain('disabled');
});

test('all five shortcuts respect busy while the customer action remains present', () => {
  const html = render({ orders: true, projects: true, board: true, ownTimes: true, calendar: true,
    documents: true, customers: true }, true);
  expect(html.match(/<nav .*?<\/nav>/s)?.[0].match(/<button [^>]*disabled/g)).toHaveLength(5);
  expect(html).toContain('Kunden öffnen');
  expect(html).not.toContain('Struktur anzeigen');
});
