import { ClipboardList, MessageCircle, Star } from 'lucide-react';
import { lazy, Suspense, useRef, useState, type FormEvent } from 'react';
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

export function Satisfaction({ customer, api, source, run, busy, first, rights }: SalesProps & { readonly first: Feedback }) {
  const [internal, setInternal] = useState(first.internal);
  const [portal, setPortal] = useState(first.portal);
  const [order, setOrder] = useState<{ number: string; title: string }>();
  const request = useRef<{ id: string; data: string } | undefined>(undefined);
  const ratings = pathFor(customer.id) + '/ratings';
  const page = portalCustomer(customer.id) + '/ratings';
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
      {!portal && <p className="crm-muted">Portalbewertungen in dieser Ansicht nicht verfügbar.</p>}
    </Panel>
    {portal && <Panel icon={Star} titleId="portal-feedback" title="Bewertungen aus dem Portal"
      caption="Rückmeldungen zu Aufträgen dieses Kunden aus den beim Abruf berücksichtigten Gesellschaften.">
      <Summary count={portal.count} stars={portal.stars} loaded={portal.items.length} />
      {order && <p>Auftrag {order.number} · {order.title}</p>}
      <ul>{portal.items.map((r, i) => <li key={r.orderId + r.submittedAt + i} className="tenant-row">
        <div className="org-unit"><small>{when(r.submittedAt)}</small>
          <strong>{r.score} von 5 Punkten</strong>{r.comment && <span>{r.comment}</span>}
        </div>
        <button className="craft-link" disabled={busy} aria-label={'Auftrag anzeigen für Bewertung ' + (i + 1)}
          onClick={() => void run(async () => setOrder(await source<{ number: string; title: string }>(
            '/projects' + pathFor(customer.id) + '/orders/' + r.orderId)), 'Auftrag abgerufen.')}>Auftrag anzeigen</button>
      </li>)}</ul>
      {portal.next && <button className="craft-action" disabled={busy} onClick={() => void run(async () => {
        const next = await source<Results<PortalRating>>(page + '?after=' + portal.next);
        setPortal({ ...next, items: portal.items.concat(next.items) });
      }, 'Weitere Bewertungen geladen.')}>Mehr Portalbewertungen</button>}
    </Panel>}
  </div>;
}
