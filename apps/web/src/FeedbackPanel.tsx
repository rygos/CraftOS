import { ClipboardList, MessageCircle, Star } from 'lucide-react';
import { lazy, Suspense, useLayoutEffect, useRef, useState, type FormEvent } from 'react';
import type { Notice } from './contracts';
import { saveFile } from './files';
import { Panel } from './design';
import { field, pathFor, portalCustomer, when, type Feedback, type InternalRating, type Page, type PortalRating,
  type Rating, type Results, type SalesProps } from './sales';
import type { CrmControls } from './customers';

function RatingForm({ save, busy }: { readonly save: (rating: Rating, form: HTMLFormElement) => void; readonly busy: boolean }) {
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const values = new FormData(event.currentTarget);
    save({ score: Number(field(values, 'score')), comment: field(values, 'comment') || null }, event.currentTarget);
  }
  return <form onSubmit={submit} autoComplete="off">
    <label>Zufriedenheit<select name="score" defaultValue="" required>
      <option disabled value="">Bitte auswählen</option>
      <option value="5">5 – Sehr zufrieden</option><option value="4">4 – Zufrieden</option>
      <option value="3">3 – Teils, teils</option><option value="2">2 – Unzufrieden</option>
      <option value="1">1 – Sehr unzufrieden</option>
    </select></label>
    <label>Kommentar (optional)<input name="comment" maxLength={800} /></label>
    <button className="craft-action primary" disabled={busy}>Bewertung abgeben</button>
  </form>;
}

type MyCase = { id: string; label: string; sharedAt: string; rated: boolean; confirmation?: boolean };
const PortalChanges = lazy(() => import('./PortalChanges').then(module => ({ default: module.PortalChanges })));
const PortalQuotes = lazy(() => import('./PortalQuotes').then(module => ({ default: module.PortalQuotes })));

export function PortalPanel(controls: CrmControls & { file: (path: string) => Promise<Blob> }) {
  const [offers, show] = useState(false);
  return <div className="crm-stack">
    <div className="org-actions sales-nav" role="group" aria-label="Meine Freigaben">
      <button type="button" className="craft-action" aria-pressed={!offers} disabled={controls.busy}
        onClick={() => show(false)}>Meine Aufträge</button>
      <button type="button" className="craft-action" aria-pressed={offers} disabled={controls.busy}
        onClick={() => show(true)}>Meine Angebote</button>
    </div>
    {offers ? <Suspense fallback={<p role="status">Angebote werden geladen …</p>}>
      <PortalQuotes {...controls} />
    </Suspense> : <PortalCases {...controls} />}
  </div>;
}

function PortalCases({ api, busy, run, file }: CrmControls & { file: (path: string) => Promise<Blob> }) {
  const [cases, setCases] = useState<Page<MyCase>>();
  const [tenant, setTenant] = useState('');
  const [selection, setSelection] = useState<MyCase>();
  const [changes, setChanges] = useState<{ path: string; label: string; first: Notice[] }>();

  async function load(id: string, more = false) {
    const page = await api<Page<MyCase>>('/portal/' + id + '/cases' + (more && cases?.next ? '?after=' + cases.next : ''));
    setCases(more && cases ? { ...page, items: cases.items.concat(page.items) } : page);
    setTenant(id);
    setSelection(undefined);
  }
  if (changes) return <Suspense fallback={<p role="status">Nachträge werden geladen …</p>}>
    <PortalChanges {...changes} api={api} run={run} busy={busy} back={() => setChanges(undefined)}
      close={() => { setChanges(undefined); setCases(undefined); }} />
  </Suspense>;
  if (selection) return <Panel icon={Star} titleId="my-review" title={selection.label}>
    <p>Nur berechtigte Mitarbeiter sehen die Bewertung. Pro Freigabe ist eine Abgabe möglich.</p>
    <RatingForm busy={busy} save={rating => void run(async () => {
      try {
        await api('/portal/' + tenant + '/cases/' + selection.id + '/rating', 'POST', rating);
        await load(tenant);
      } catch (reason) {
        if (reason === 403 || reason === 404 || reason === 409) {
          setSelection(undefined);
          setCases(undefined);
        }
        throw reason;
      }
    }, 'Vielen Dank für Ihre Bewertung.', 'Bitte wählen Sie eine Bewertung von 1 bis 5.')}/>
    <div><button className="craft-link" disabled={busy} onClick={() => setSelection(undefined)}>Zurück zu meinen Vorgängen</button></div>
  </Panel>;
  return <Panel icon={ClipboardList} titleId="my-portal" title="Freigegebene Vorgänge">
    <p>Geben Sie die Mandanten-ID aus der Freigabe Ihres Handwerksbetriebs ein.</p>
    <form onSubmit={event => {
      event.preventDefault();
      const id = field(new FormData(event.currentTarget), 'tenant');
      setCases(undefined);
      void run(() => load(id), 'Freigegebene Vorgänge geladen.');
    }}>
      <label>Mandanten-ID des Betriebs<input name="tenant" required maxLength={36} autoComplete="off"
        defaultValue={tenant} onChange={() => setCases(undefined)}
        pattern="[a-fA-F0-9]{8}-[a-fA-F0-9]{4}-[a-fA-F0-9]{4}-[a-fA-F0-9]{4}-[a-fA-F0-9]{12}" /></label>
      <button className="craft-action" disabled={busy}>Meine Vorgänge anzeigen</button>
    </form>
    {cases && (!cases.items.length ? <p>Keine Vorgänge für dieses Konto freigegeben.</p> :
      <ul>{cases.items.map(c => <li className="tenant-row" key={c.id}>
        <div className="org-unit"><strong>{c.label}</strong><small>Freigegeben am {when(c.sharedAt)}</small></div>
        <button className="craft-action" disabled={busy} aria-label={'Nachträge ' + c.label} onClick={() => void run(async () => {
          const path = '/portal/' + tenant + '/cases/' + c.id + '/changes';
          try {
            const response = await api<{ items: Notice[] }>(path);
            setChanges({ path, label: c.label, first: response.items });
          } catch (reason) {
            if (reason === 403 || reason === 404) setCases(undefined);
            throw reason;
          }
        }, 'Nachträge geladen.')}>Nachträge</button>
        {c.confirmation && <button className="craft-action" disabled={busy} onClick={() => void run(async () => {
          try {
            saveFile(await file('/portal/' + tenant + '/cases/' + c.id + '/confirmation/pdf'),
              'Auftragsbestaetigung-' + c.id + '.pdf');
          } catch (reason) {
            if (reason === 403 || reason === 404) setCases(undefined);
            throw reason;
          }
        }, 'Bestätigung heruntergeladen.')}>Auftragsbestätigung als PDF</button>}
        {c.rated ? <span>Bewertung abgegeben</span> : <button className="craft-action" disabled={busy}
          aria-label={'Bewerten: ' + c.label} onClick={() => setSelection(c)}>Bewerten</button>}
      </li>)}</ul>)}
    {cases?.next && <button className="craft-action" disabled={busy}
      onClick={() => void run(() => load(tenant, true), 'Weitere Vorgänge geladen.')}>Weitere Vorgänge</button>}
  </Panel>;
}

function Summary({ count, stars, loaded }: { readonly count: number; readonly stars: number; readonly loaded: number }) {
  const aggregate = count === 0 ? '0 Bewertungen · Kein Mittelwert.' :
    (stars / count).toLocaleString('de-DE', { maximumFractionDigits: 2 }) + ' von 5 Punkten im Mittel · ' +
      count + (count === 1 ? ' Bewertung' : ' Bewertungen');
  return <>
    <p>{'Zuletzt vom Server für diese Ansicht gelieferter Lesebereich: ' + aggregate}</p>
    <p className="crm-muted">{loaded + (loaded === 1 ? ' Eintrag geladen.' : ' Einträge geladen.')}</p>
  </>;
}

type PortalOrder = { readonly number: string; readonly title: string };
type PortalRequest = symbol;

// One displayed result at a time; tokens only identify local requests in this view.
export type PortalRatingState =
  | { readonly kind: 'ready'; readonly page: Results<PortalRating>; readonly order?: PortalOrder;
      readonly orderRequest?: PortalRequest }
  | { readonly kind: 'loading'; readonly request: PortalRequest }
  | { readonly kind: 'unavailable' };

export function initialPortalRatings(page: Results<PortalRating>): PortalRatingState {
  return { kind: 'ready', page };
}

export function beginPortalPage(state: PortalRatingState, request: PortalRequest, after: string | null): PortalRatingState {
  if (state.kind === 'loading' || (after !== null && (state.kind !== 'ready' || state.page.next !== after)))
    return state;
  return { kind: 'loading', request };
}

export function finishPortalPage(state: PortalRatingState, request: PortalRequest,
  page?: Results<PortalRating>): PortalRatingState {
  if (state.kind !== 'loading' || state.request !== request) return state;
  return page ? initialPortalRatings(page) : { kind: 'unavailable' };
}

export function beginPortalOrder(state: PortalRatingState, request: PortalRequest, row: PortalRating): PortalRatingState {
  if (state.kind !== 'ready' || !state.page.items.includes(row)) return state;
  return { kind: 'ready', page: state.page, orderRequest: request };
}

export function finishPortalOrder(state: PortalRatingState, request: PortalRequest, order?: PortalOrder): PortalRatingState {
  if (state.kind !== 'ready' || state.orderRequest !== request) return state;
  return { kind: 'ready', page: state.page, ...(order ? { order } : {}) };
}

export function currentPortalTransition(state: PortalRatingState, lifetime: symbol | undefined, owner: symbol,
  change: (previous: PortalRatingState) => PortalRatingState): PortalRatingState {
  return lifetime === owner ? change(state) : state;
}

// The visible result is the feedback for a read. No global success notice is
// necessary: a discarded completion must not announce that a result was loaded.
export function runPortalRead<T>(run: SalesProps['run'],
  begin: () => ((value?: T) => boolean) | undefined, read: () => Promise<T>): Promise<void> {
  return run(async () => {
    const finish = begin();
    if (!finish) return;
    try {
      finish(await read());
    } catch (reason) {
      // Only a current request may hand an error to the existing shared handler.
      if (finish()) throw reason;
    }
  }, '');
}

export function PortalRatingsView({ state, busy, load, open }: {
  readonly state: PortalRatingState;
  readonly busy: boolean;
  readonly load: (after: string | null) => void;
  readonly open: (row: PortalRating) => void;
}) {
  const page = state.kind === 'ready' ? state.page : undefined;
  const order = state.kind === 'ready' ? state.order : undefined;
  const waiting = state.kind === 'loading';
  return <Panel icon={Star} titleId="portal-feedback" title="Bewertungen aus dem Portal"
    caption="Rückmeldungen zu Aufträgen dieses Kunden aus den beim Abruf berücksichtigten Gesellschaften.">
    {page ? <>
      <Summary count={page.count} stars={page.stars} loaded={page.items.length} />
      {order && <p>Auftrag {order.number} · {order.title}</p>}
      {page.items.length === 0 && page.count > 0 && <p>Auf dieser Seite sind keine Bewertungen vorhanden.</p>}
      <ul>{page.items.map((row, i) => <li key={row.orderId + row.submittedAt + i} className="tenant-row">
        <div className="org-unit"><small>{when(row.submittedAt)}</small>
          <strong>{row.score} von 5 Punkten</strong>{row.comment && <span>{row.comment}</span>}
        </div>
        <button type="button" className="craft-link" disabled={busy} aria-label={'Auftrag anzeigen für Bewertung ' + (i + 1)}
          onClick={() => open(row)}>Auftrag anzeigen</button>
      </li>)}</ul>
    </> : <p role="status">{waiting ? 'Portalbewertungen werden geladen …' : 'Portalbewertungen konnten nicht geladen werden.'}</p>}
    <div className="org-actions">
      <button type="button" className="craft-action" disabled={busy || waiting}
        onClick={() => load(null)}>Erste Seite</button>
      {page?.next && <button type="button" className="craft-action" disabled={busy}
        onClick={() => load(page.next)}>Nächste Seite</button>}
    </div>
  </Panel>;
}

function PortalRatings({ customerId, first, source, run, busy }: {
  readonly customerId: string;
  readonly first: Results<PortalRating>;
  readonly source: SalesProps['source'];
  readonly run: SalesProps['run'];
  readonly busy: boolean;
}) {
  const [state, setState] = useState(() => initialPortalRatings(first));
  const latest = useRef(state);
  const lifetime = useRef<symbol | undefined>(undefined);
  useLayoutEffect(() => {
    const current = Symbol();
    lifetime.current = current;
    return () => { if (lifetime.current === current) lifetime.current = undefined; };
  }, []);

  function transition(owner: symbol, change: (previous: PortalRatingState) => PortalRatingState) {
    const previous = latest.current;
    const next = currentPortalTransition(previous, lifetime.current, owner, change);
    if (next === previous) return false;
    latest.current = next;
    setState(next);
    return true;
  }

  function load(after: string | null) {
    void runPortalRead<Results<PortalRating>>(run, () => {
      const owner = lifetime.current;
      const request = Symbol();
      if (!owner || !transition(owner, previous => beginPortalPage(previous, request, after))) return;
      return page => transition(owner, previous => finishPortalPage(previous, request, page));
    }, () => source<Results<PortalRating>>(portalCustomer(customerId) + '/ratings' +
      (after === null ? '' : '?after=' + after)));
  }

  function open(row: PortalRating) {
    void runPortalRead<PortalOrder>(run, () => {
      const owner = lifetime.current;
      const request = Symbol();
      if (!owner || !transition(owner, previous => beginPortalOrder(previous, request, row))) return;
      return order => transition(owner, previous => finishPortalOrder(previous, request, order));
    }, () => source<PortalOrder>('/projects' + pathFor(customerId) + '/orders/' + row.orderId));
  }

  return <PortalRatingsView state={state} busy={busy} load={load} open={open} />;
}

export function Satisfaction({ customer, api, source, run, busy, first, rights }: SalesProps & { readonly first: Feedback }) {
  const [internal, setInternal] = useState(first.internal);
  const request = useRef<{ id: string; data: string } | undefined>(undefined);
  const ratings = pathFor(customer.id) + '/ratings';
  return <div className="work-pair">
    <Panel icon={MessageCircle} titleId="crm-feedback" title="Direktes Kundenfeedback"
      caption="Direkt im Kundenstamm erfasste Rückmeldungen dieses Kunden im Mandanten.">
      <Summary count={internal.count} stars={internal.stars} loaded={internal.items.length} />
      {rights.editFeedback && !customer.archived && <RatingForm busy={busy} save={(rating, form) => void run(async () => {
        const data = JSON.stringify(rating);
        if (request.current?.data !== data) request.current = { id: crypto.randomUUID(), data };
        await api(ratings, 'POST', { ...rating, requestId: request.current.id });
        setInternal(await api<Results<InternalRating>>(ratings));
        request.current = undefined;
        form.reset();
      }, 'Kundenfeedback gespeichert.')} />}
      <ul>{internal.items.map(r => <li key={r.id} className="org-unit">
        <small>{when(r.occurredAt)}</small><strong>{r.score} von 5 Punkten</strong>{r.comment && <span>{r.comment}</span>}
      </li>)}</ul>
      {internal.next && <button className="craft-action" disabled={busy} onClick={() => void run(async () => {
        const next = await api<Results<InternalRating>>(ratings + '?after=' + internal.next);
        setInternal({ ...next, items: internal.items.concat(next.items) });
      }, 'Weitere Rückmeldungen geladen.')}>Mehr direktes Feedback</button>}
      {!first.portal && <p className="crm-muted">Portalbewertungen in dieser Ansicht nicht verfügbar.</p>}
    </Panel>
    {first.portal && <PortalRatings key={customer.id} customerId={customer.id} first={first.portal}
      source={source} run={run} busy={busy} />}
  </div>;
}
