import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { DeliveryList, deliveryPath, PeriodInbox } from './PeriodInbox';

const controls = { companies: { items: [{ id: 'werk', name: 'Beispielwerk' }], next: null },
  busy: false, clear: () => {}, run: async () => {}, api: async () => { throw Error('Keine automatische Anfrage'); } };
const item = { id: 'monat', month: '2025-01', version: 3, previousId: 'vorgaenger',
  receiptId: null, receivedAt: null, retryAfter: null };

test('only permitted destinations are offered and opening the page never dispatches anything', () => {
  const pay = renderToStaticMarkup(<PeriodInbox {...controls} payroll projects={false} />);
  expect(pay).toContain('Hilfe: Monatszeiten übernehmen');
  expect(pay).toContain('getrennte Eingänge');
  expect(pay).toContain('Lohneingang');
  expect(pay).not.toContain('Projekteingang');
  const projects = renderToStaticMarkup(<PeriodInbox {...controls} payroll={false} projects />);
  expect(projects).toContain('Projekteingang');
  expect(projects).not.toContain('Lohneingang');
  expect(deliveryPath('werk', 'payroll')).toBe('/time-tracking/companies/werk/handoffs/payroll');
  expect(deliveryPath('werk', 'projects')).toBe('/time-tracking/companies/werk/handoffs/projects');
});

test('the inbox shows a single explicit action, a live attempt or a dated receipt and no source data', () => {
  function render(change: Partial<Record<'receiptId' | 'receivedAt' | 'retryAfter', string>>) {
    return renderToStaticMarkup(<DeliveryList busy={false} target="projects" receive={() => {}} more={() => {}}
      page={{ items: [{ ...item, ...change, ...{ employee: 'vertraulich', work: 'Rohzeit' } }], next: 'seite' }} />);
  }
  const open = render({});
  expect(open).toContain('01.2025 · Version 3');
  expect(open).toContain('vorgaenger');
  expect(open).toContain('Für Projekt übernehmen');
  expect(open).not.toMatch(/Für Lohn|vertraulich|Rohzeit/);
  expect(open).toContain('Weitere Monatsstände');
  const lease = render({ retryAfter: '2025-02-01T10:00:30Z' });
  expect(lease).toContain('Empfang noch unbestätigt');
  expect(lease).not.toContain('Für Projekt übernehmen');
  const done = render({ receiptId: 'beleg-a', receivedAt: '2025-02-01T10:00:00Z' });
  expect(done).toContain('Beleg beleg-a');
  expect(done).toContain('11:00 UTC+01:00');
  expect(done).not.toContain('Für Projekt übernehmen');
});
