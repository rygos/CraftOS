import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test, vi } from 'vitest';
import { beginPortalOrder, beginPortalPage, currentPortalTransition, finishPortalOrder, finishPortalPage,
  initialPortalRatings, PortalRatingsView, runPortalRead, Satisfaction, type PortalRatingState } from './FeedbackPanel';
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
  expect(portalPanel).toContain('Nächste Seite');
  expect(portalPanel).toContain('Erste Seite');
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
  expect(html).not.toContain('Nächste Seite');
  expect(html).not.toContain('Erste Seite');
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
  expect(html).not.toContain('Nächste Seite');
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

const oldPage: Results<PortalRating> = { count: 28, stars: 92, items: [portal], next: 'portal-cursor' };
const newRow: PortalRating = { ...portal, orderId: 'other-order', companyId: 'other-company',
  score: 3, comment: 'Aktueller Test' };
const newPage: Results<PortalRating> = { count: 9, stars: 27, items: [newRow], next: null };
const oldOrder = { number: 'TEST-1', title: 'Vorheriger Auftrag' };
const newOrder = { number: 'TEST-2', title: 'Aktueller Auftrag' };

function portalMarkup(state: PortalRatingState, busy = false) {
  const unexpected = vi.fn(() => { throw Error('Keine automatische Anfrage'); });
  const html = renderToStaticMarkup(<PortalRatingsView state={state} busy={busy} load={unexpected} open={unexpected} />);
  expect(unexpected).not.toHaveBeenCalled();
  return html;
}

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((accept, decline) => { resolve = accept; reject = decline; });
  return { promise, resolve, reject };
}

test('explicit next-page loading clears the previous result, totals and order before replacing the page', () => {
  const initial = initialPortalRatings(oldPage);
  const orderRequest = Symbol();
  const withOrder = finishPortalOrder(beginPortalOrder(initial, orderRequest, portal), orderRequest, oldOrder);
  expect(portalMarkup(withOrder)).toContain('Vorheriger Auftrag');
  const request = Symbol();
  const loading = beginPortalPage(withOrder, request, 'portal-cursor');
  expect(loading).toEqual({ kind: 'loading', request });
  const pending = portalMarkup(loading);
  expect(pending).toContain('Portalbewertungen werden geladen');
  expect(pending).not.toContain('Vorheriger Auftrag');
  expect(pending).not.toContain('Portal-Test');
  expect(pending).not.toContain('28 Bewertungen');
  expect(pending).not.toContain('0 Bewertungen');
  expect(pending).not.toContain('Nächste Seite');
  expect(pending).toMatch(/<button[^>]+disabled=""[^>]*>Erste Seite<\/button>/);
  const replaced = finishPortalPage(loading, request, newPage);
  expect(replaced).toEqual({ kind: 'ready', page: newPage });
  const html = portalMarkup(replaced);
  expect(html).toContain('Aktueller Test');
  expect(html).toContain('3 von 5 Punkten im Mittel · 9 Bewertungen');
  expect(html).toContain('1 Eintrag geladen.');
  expect(html).not.toContain('Portal-Test');
  expect(html).not.toContain('Vorheriger Auftrag');
  expect(html).not.toContain('28 Bewertungen');
  expect(html).not.toContain('Nächste Seite');
  expect(html).toContain('Erste Seite');
  expect(initial).toEqual({ kind: 'ready', page: oldPage });
});

test('failed current page is unavailable rather than stale or zero and only explicit first-page retry is offered', () => {
  const request = Symbol();
  const loading = beginPortalPage(initialPortalRatings(oldPage), request, 'portal-cursor');
  const failed = finishPortalPage(loading, request);
  const html = portalMarkup(failed);
  expect(failed).toEqual({ kind: 'unavailable' });
  expect(html).toContain('Portalbewertungen konnten nicht geladen werden.');
  expect(html).not.toContain('Portal-Test');
  expect(html).not.toContain('28 Bewertungen');
  expect(html).not.toContain('0 Bewertungen');
  expect(html).not.toContain('Auftrag anzeigen');
  expect(html).not.toContain('Nächste Seite');
  expect(html).toMatch(/<button type="button" class="craft-action">Erste Seite<\/button>/);
  expect(beginPortalPage(failed, Symbol(), 'portal-cursor')).toBe(failed);
  const retry = Symbol();
  const retried = beginPortalPage(failed, retry, null);
  const recovered = finishPortalPage(retried, retry, newPage);
  expect(portalMarkup(recovered)).toContain('Aktueller Test');
  expect(portalMarkup(recovered)).not.toContain('Portal-Test');
});

test('only the exact current cursor and row may start an explicit request', () => {
  const initial = initialPortalRatings(oldPage);
  expect(beginPortalPage(initial, Symbol(), 'foreign-cursor')).toBe(initial);
  expect(beginPortalOrder(initial, Symbol(), newRow)).toBe(initial);
  expect(beginPortalOrder(initial, Symbol(), { ...portal })).toBe(initial);
  const request = Symbol();
  const waiting = beginPortalPage(initial, request, 'portal-cursor');
  expect(beginPortalPage(waiting, Symbol(), null)).toBe(waiting);
  expect(beginPortalOrder(waiting, Symbol(), portal)).toBe(waiting);
  const changed = finishPortalPage(waiting, request, newPage);
  expect(beginPortalPage(changed, Symbol(), 'portal-cursor')).toBe(changed);
  expect(beginPortalOrder(changed, Symbol(), portal)).toBe(changed);
  expect(beginPortalPage(changed, Symbol(), null).kind).toBe('loading');
});

test('an earlier order result or failure cannot restore a preview across a later page or order request', () => {
  const initial = initialPortalRatings(oldPage);
  const first = Symbol();
  const second = Symbol();
  const firstOrder = beginPortalOrder(initial, first, portal);
  const secondOrder = beginPortalOrder(firstOrder, second, portal);
  expect(finishPortalOrder(secondOrder, first, oldOrder)).toBe(secondOrder);
  expect(finishPortalOrder(secondOrder, first)).toBe(secondOrder);
  const shown = finishPortalOrder(secondOrder, second, newOrder);
  expect(portalMarkup(shown)).toContain('Aktueller Auftrag');
  const third = Symbol();
  const waitingOrder = beginPortalOrder(shown, third, portal);
  expect(portalMarkup(waitingOrder)).not.toContain('Aktueller Auftrag');
  const next = Symbol();
  const pending = beginPortalPage(waitingOrder, next, 'portal-cursor');
  expect(finishPortalOrder(pending, third, oldOrder)).toBe(pending);
  expect(finishPortalOrder(pending, third)).toBe(pending);
  const replaced = finishPortalPage(pending, next, newPage);
  expect(finishPortalOrder(replaced, third, oldOrder)).toBe(replaced);
  expect(portalMarkup(replaced)).not.toContain('Vorheriger Auftrag');
});

test('failed current order preview retains only the current page and no previous preview', () => {
  const request = Symbol();
  const initial = initialPortalRatings(oldPage);
  const shown = finishPortalOrder(beginPortalOrder(initial, request, portal), request, oldOrder);
  const retry = Symbol();
  const waiting = beginPortalOrder(shown, retry, portal);
  const failed = finishPortalOrder(waiting, retry);
  expect(failed).toEqual({ kind: 'ready', page: oldPage });
  const html = portalMarkup(failed);
  expect(html).toContain('Portal-Test');
  expect(html).not.toContain('Vorheriger Auftrag');
  expect(html).toContain('Nächste Seite');
});

test('deferred earlier page success and failure cannot change a different view lifetime or newer request', async () => {
  const firstOwner = Symbol();
  const secondOwner = Symbol();
  const thirdOwner = Symbol();
  const firstRequest = Symbol();
  const secondRequest = Symbol();
  const thirdRequest = Symbol();
  let lifetime: symbol | undefined = firstOwner;
  let current = beginPortalPage(initialPortalRatings(oldPage), firstRequest, 'portal-cursor');
  function settle(owner: symbol, request: symbol, page?: Results<PortalRating>) {
    current = currentPortalTransition(current, lifetime, owner, previous => finishPortalPage(previous, request, page));
  }
  const first = deferred<Results<PortalRating>>();
  const firstDone = first.promise.then(page => settle(firstOwner, firstRequest, page), () => settle(firstOwner, firstRequest));
  // A new keyed view has its own lifetime and a fresh initial result.
  lifetime = secondOwner;
  current = beginPortalPage(initialPortalRatings(newPage), secondRequest, null);
  const second = deferred<Results<PortalRating>>();
  const secondDone = second.promise.then(page => settle(secondOwner, secondRequest, page), () => settle(secondOwner, secondRequest));
  first.resolve(oldPage);
  await firstDone;
  expect(current).toEqual({ kind: 'loading', request: secondRequest });
  lifetime = thirdOwner;
  current = beginPortalPage(initialPortalRatings(newPage), thirdRequest, null);
  const third = deferred<Results<PortalRating>>();
  const thirdDone = third.promise.then(page => settle(thirdOwner, thirdRequest, page), () => settle(thirdOwner, thirdRequest));
  second.reject(403);
  await secondDone;
  expect(current).toEqual({ kind: 'loading', request: thirdRequest });
  third.resolve(newPage);
  await thirdDone;
  expect(current).toEqual({ kind: 'ready', page: newPage });
  const shown = current;
  settle(thirdOwner, thirdRequest, oldPage);
  expect(current).toBe(shown);
  lifetime = undefined;
  const afterRetirement = currentPortalTransition(current, lifetime, thirdOwner,
    previous => beginPortalPage(previous, Symbol(), null));
  expect(afterRetirement).toBe(shown);
  expect(portalMarkup(current)).not.toContain('Portal-Test');
});

test('current request tokens are exact even within one lifetime, with no unsolicited requests or false empty results', () => {
  const owner = Symbol();
  const request = Symbol();
  const pending = beginPortalPage(initialPortalRatings(oldPage), request, 'portal-cursor');
  const ignored = currentPortalTransition(pending, owner, owner, previous => finishPortalPage(previous, Symbol(), oldPage));
  expect(ignored).toBe(pending);
  const emptyPage = { count: 9, stars: 27, items: [], next: null };
  const page = finishPortalPage(pending, request, emptyPage);
  const html = portalMarkup(page);
  expect(html).toContain('Auf dieser Seite sind keine Bewertungen vorhanden.');
  expect(html).toContain('3 von 5 Punkten im Mittel · 9 Bewertungen');
  expect(html).toContain('0 Einträge geladen.');
  expect(html).not.toContain('0 Bewertungen · Kein Mittelwert.');
  expect(html).not.toContain('Portal-Test');
  expect(html).not.toContain('Nächste Seite');
  expect(portalMarkup(page, true)).toMatch(/<button[^>]+disabled=""[^>]*>Erste Seite<\/button>/);
});

test('portal read actions use an empty success notice, and a no-op start performs no read', async () => {
  const run = vi.fn(async (action: () => Promise<void>, _success: string) => action());
  const read = vi.fn(async () => newPage);
  const finish = vi.fn((_page?: Results<PortalRating>) => true);
  await runPortalRead(run, () => undefined, read);
  expect(read).not.toHaveBeenCalled();
  expect(run.mock.calls[0]?.[1]).toBe('');
  await runPortalRead(run, () => finish, read);
  expect(read).toHaveBeenCalledTimes(1);
  expect(finish).toHaveBeenCalledTimes(1);
  expect(finish).toHaveBeenCalledWith(newPage);
  expect(run.mock.calls.map(call => call[1])).toEqual(['', '']);
});

test('a current page 401 reaches the existing error handler, but a retired view 401 cannot change a newer page', async () => {
  // Synthetic response and lifetime transitions, not a live authentication or recall test.
  const run = vi.fn(async (action: () => Promise<void>, _success: string) => action());
  const oldOwner = Symbol();
  const newOwner = Symbol();
  let lifetime: symbol | undefined = oldOwner;
  const oldRequest = Symbol();
  let current = beginPortalPage(initialPortalRatings(oldPage), oldRequest, 'portal-cursor');
  function finish(owner: symbol, request: symbol, page?: Results<PortalRating>) {
    const next = currentPortalTransition(current, lifetime, owner, previous => finishPortalPage(previous, request, page));
    if (next === current) return false;
    current = next;
    return true;
  }
  const rejected = deferred<Results<PortalRating>>();
  const stale = runPortalRead<Results<PortalRating>>(run, () => page => finish(oldOwner, oldRequest, page), () => rejected.promise);
  const newRequest = Symbol();
  lifetime = newOwner;
  current = beginPortalPage(initialPortalRatings(newPage), newRequest, null);
  const latest = runPortalRead<Results<PortalRating>>(run, () => page => finish(newOwner, newRequest, page), async () => newPage);
  await latest;
  const shown = current;
  rejected.reject(401);
  await expect(stale).resolves.toBeUndefined();
  expect(current).toBe(shown);
  expect(portalMarkup(current)).toContain('Aktueller Test');

  const currentRequest = Symbol();
  current = beginPortalPage(current, currentRequest, null);
  await expect(runPortalRead<Results<PortalRating>>(run, () => page => finish(newOwner, currentRequest, page),
    async () => { throw 401; })).rejects.toBe(401);
  expect(current).toEqual({ kind: 'unavailable' });
  expect(portalMarkup(current)).not.toContain('Aktueller Test');
  expect(run.mock.calls.map(call => call[1])).toEqual(['', '', '']);
});

test('a superseded order 401 is ignored while a current order 401 is still forwarded', async () => {
  const run = vi.fn(async (action: () => Promise<void>, _success: string) => action());
  const owner = Symbol();
  const oldRequest = Symbol();
  let current = beginPortalOrder(initialPortalRatings(oldPage), oldRequest, portal);
  function finish(request: symbol, order?: typeof oldOrder) {
    const next = currentPortalTransition(current, owner, owner, previous => finishPortalOrder(previous, request, order));
    if (next === current) return false;
    current = next;
    return true;
  }
  const earlier = deferred<typeof oldOrder>();
  const stale = runPortalRead<typeof oldOrder>(run, () => order => finish(oldRequest, order), () => earlier.promise);
  const pageRequest = Symbol();
  current = finishPortalPage(beginPortalPage(current, pageRequest, 'portal-cursor'), pageRequest, newPage);
  const shown = current;
  earlier.reject(401);
  await expect(stale).resolves.toBeUndefined();
  expect(current).toBe(shown);
  const request = Symbol();
  current = beginPortalOrder(current, request, newRow);
  await expect(runPortalRead<typeof oldOrder>(run, () => order => finish(request, order), async () => { throw 401; })).rejects.toBe(401);
  expect(current).toEqual({ kind: 'ready', page: newPage });
  expect(portalMarkup(current)).not.toContain('Vorheriger Auftrag');
  expect(run.mock.calls.map(call => call[1])).toEqual(['', '']);
});
