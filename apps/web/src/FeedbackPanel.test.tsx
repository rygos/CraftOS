import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test, vi } from 'vitest';
import { Satisfaction } from './FeedbackPanel';
import type { ActivityRights, Feedback, InternalRating, PortalRating, Results, SalesProps } from './sales';

const direct: InternalRating = { id: 'synthetic-rating', score: 2, occurredAt: '2026-03-01T10:00:00Z', comment: 'Direkter Test' };
const portal: PortalRating = { orderId: 'synthetic-order', companyId: 'synthetic-company', score: 5,
  submittedAt: '2026-03-01T10:00:00Z', comment: 'Portal-Test' };
const empty = <T,>(): Results<T> => ({ count: 0, stars: 0, items: [], next: null });

function render(first: Feedback, options: { edit?: boolean; archived?: boolean; busy?: boolean } = {}) {
  const unexpected = vi.fn(async () => { throw Error('Keine automatische Anfrage'); });
  const props: SalesProps = {
    customer: { id: 'synthetic-customer', number: 'K-1', kind: 'private', name: 'Testkunde', revision: 1,
      archived: options.archived ?? false },
    rights: { readFeedback: true, readOrders: first.portal !== undefined, editFeedback: options.edit ?? false } as ActivityRights,
    addresses: false, api: unexpected, source: unexpected, file: unexpected, run: unexpected, busy: options.busy ?? false
  };
  const html = renderToStaticMarkup(<Satisfaction {...props} first={first} />);
  expect(unexpected).not.toHaveBeenCalled();
  return html;
}

test('direct and portal scopes use separate server totals and means rather than loaded row scores', () => {
  const html = render({
    internal: { count: 30, stars: 81, items: [direct], next: 'direct-cursor' },
    portal: { count: 28, stars: 92, items: [portal], next: 'portal-cursor' }
  });
  const [directPanel, portalPanel] = html.split('<section class="craft-panel" aria-labelledby="portal-feedback">');
  expect(portalPanel).toBeDefined();
  expect(directPanel).toContain('aria-labelledby="crm-feedback"');
  expect(directPanel).toContain('Direkt im Kundenstamm erfasste Rückmeldungen dieses Kunden im Mandanten.');
  expect(directPanel).toContain('Zuletzt vom Server für diese Ansicht gelieferter Lesebereich: 2,7 von 5 Punkten im Mittel · 30 Bewertungen');
  expect(directPanel).toContain('1 Eintrag geladen.');
  expect(directPanel).toContain('Direkter Test');
  expect(directPanel).toContain('Mehr direktes Feedback');
  expect(directPanel).not.toContain('Portal-Test');
  expect(portalPanel).toContain('Rückmeldungen zu Aufträgen dieses Kunden aus den beim Abruf berücksichtigten Gesellschaften.');
  expect(portalPanel).toContain('Zuletzt vom Server für diese Ansicht gelieferter Lesebereich: 3,29 von 5 Punkten im Mittel · 28 Bewertungen');
  expect(portalPanel).toContain('1 Eintrag geladen.');
  expect(portalPanel).toContain('Portal-Test');
  expect(portalPanel).toContain('Mehr Portalbewertungen');
  expect(portalPanel).toContain('Auftrag anzeigen für Bewertung 1');
  expect(portalPanel).not.toContain('Direkter Test');
  expect(html).not.toContain('synthetic-company');
  expect(html).not.toContain('synthetic-order');
  expect(html).not.toContain('synthetic-customer');
});

test('missing portal remains unavailable, not zero or a fabricated portal panel', () => {
  const html = render({ internal: { count: 1, stars: 2, items: [direct], next: null } });
  expect(html).toContain('2 von 5 Punkten im Mittel · 1 Bewertung');
  expect(html).not.toContain('1 Bewertungen');
  expect(html).toContain('1 Eintrag geladen.');
  expect(html).toContain('Portalbewertungen in dieser Ansicht nicht verfügbar.');
  expect(html).not.toContain('0 Bewertungen');
  expect(html).not.toContain('id="portal-feedback"');
  expect(html).not.toContain('Mehr Portalbewertungen');
  expect(html).not.toContain('Bewertung abgeben');
});

test('actual empty visible scopes are zero without a mean and show zero loaded entries', () => {
  const html = render({ internal: empty<InternalRating>(), portal: empty<PortalRating>() });
  expect(html).toContain('id="portal-feedback"');
  expect(html.match(/0 Bewertungen · Kein Mittelwert\./g)).toHaveLength(2);
  expect(html.match(/0 Einträge geladen\./g)).toHaveLength(2);
  expect(html).not.toContain('Portalbewertungen in dieser Ansicht nicht verfügbar.');
  expect(html).not.toContain('NaN');
  expect(html).not.toContain('Infinity');
  expect(html).not.toContain('Mehr direktes Feedback');
  expect(html).not.toContain('Mehr Portalbewertungen');
});

test('loaded plural remains separate and existing edit, archived and busy controls are unchanged', () => {
  const first: Feedback = { internal: { count: 4, stars: 15,
    items: [direct, { ...direct, id: 'synthetic-rating-2', score: 3 }], next: 'cursor' } };
  const editable = render(first, { edit: true });
  expect(editable).toContain('3,75 von 5 Punkten im Mittel · 4 Bewertungen');
  expect(editable).toContain('2 Einträge geladen.');
  expect(editable).toContain('Bewertung abgeben');
  expect(render(first, { edit: true, archived: true })).not.toContain('Bewertung abgeben');
  expect(render(first)).not.toContain('Bewertung abgeben');
  const busy = render(first, { edit: true, busy: true });
  expect(busy).toMatch(/<button[^>]+disabled=""[^>]*>Bewertung abgeben<\/button>/);
  expect(busy).toMatch(/<button[^>]+disabled=""[^>]*>Mehr direktes Feedback<\/button>/);
});
