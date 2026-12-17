import { ClipboardCheck, MessagesSquare } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { EmptyState, Panel } from './design';
import { Satisfaction } from './FeedbackPanel';
import { Pipeline } from './Pipeline';
import { TermsPanel } from './TermsPanel';
import { InternalTasks } from './MessageTasks';
import { Timeline } from './Timeline';
import { areas, field, loadArea, pathFor, sections, when, type Area, type Credit, type Note, type Page,
  type SalesProps, type Workspace } from './sales';

function ConversationNotes({ api, customer, rights, run, busy, first }: SalesProps & { readonly first: Page<Note> }) {
  const [notes, setNotes] = useState(first);
  const path = pathFor(customer.id) + '/notes';
  return <Panel icon={MessagesSquare} titleId="sales-notes" title="Gesprächsnotizen">
    {!customer.archived && rights.editNotes && <form autoComplete="off" onSubmit={event => {
      event.preventDefault();
      const form = event.currentTarget;
      const data = new FormData(form);
      void run(async () => {
        await api(path, 'POST', { body: field(data, 'body'), private: field(data, 'scope') === 'private' });
        setNotes(await api<Page<Note>>(path));
        form.reset();
      }, 'Gesprächsnotiz gespeichert.');
    }}>
      <label className="note-text">Gesprächsnotiz<textarea name="body" rows={2} maxLength={1600} required /></label>
      <label>Sichtbarkeit<select name="scope"><option value="private">Nur ich</option><option value="team">Berechtigtes Team</option></select></label>
      <button className="craft-action primary" disabled={busy}>Notiz speichern</button>
    </form>}
    {!notes.items.length ? <EmptyState icon={MessagesSquare}>Keine sichtbaren Notizen.</EmptyState> : <ul>{notes.items.map(note =>
      <li className="org-unit" key={note.id}><small>{note.private ? 'Privat' : 'Team'} · {when(note.occurredAt)}</small>
        <span>{note.body}</span></li>)}</ul>}
    {notes.next && <button className="craft-action" disabled={busy} onClick={() => void run(async () => {
      const result = await api<Page<Note>>(path + '?after=' + notes.next);
      setNotes({ ...result, items: notes.items.concat(result.items) });
    }, 'Weitere Notizen geladen.')}>Weitere Notizen</button>}
  </Panel>;
}

function CreditPanel({ api, customer, run, busy, first }: SalesProps & { readonly first: Credit }) {
  const [profile, setProfile] = useState(first);
  const [receipt, setReceipt] = useState(false);
  function configure(data?: FormData) {
    void run(async () => {
      setReceipt(false);
      setProfile(await api<Credit>('/credit', 'PUT', {
        revision: profile.revision, enabled: !!data, ...(data ? {
          provider: 'synthetic-v1', purpose: 'test', approval: field(data, 'approval'), basis: field(data, 'basis'),
          retentionDays: Number(field(data, 'days'))
        } : {})
      }));
    }, data ? 'Testadapter aktiviert.' : 'Testadapter deaktiviert.');
  }
  return <Panel icon={ClipboardCheck} titleId="credit" title="Optionale Bonitätsprüfung">
    <p>Nur für einen synthetischen Test. Das Verfahren versendet keine Kundendaten und liefert keine Bonitätsauskunft.</p>
    {!profile.available ? <p>In dieser Umgebung ist kein Anbieter verfügbar.</p> : profile.enabled ? <>
      <p>Lokaler Testadapter aktiv · Testvorgabe zur Aufbewahrung von höchstens {profile.retentionDays} Tagen</p>
      <div className="org-actions">
        {!customer.archived && <button className="craft-action primary" disabled={busy} onClick={() => void run(async () => {
          setReceipt(false);
          const result = await api<{ result: string }>(pathFor(customer.id) + '/credit', 'POST',
            { reference: 'DEMO-OK', revision: profile.revision });
          setReceipt(result.result === 'test-received');
        }, 'Test abgeschlossen.')}>Testanfrage auslösen</button>}
        {profile.canConfigure && <button className="craft-action" disabled={busy}
          onClick={() => configure()}>Testadapter deaktivieren</button>}
      </div>
      {receipt && <p>Die feste Testreferenz DEMO-OK wurde bestätigt.</p>}
    </> : <>
      <p>Die Prüfung ist deaktiviert. Für den Test werden zwei getrennte Prüfreferenzen benötigt.</p>
      {profile.canConfigure && <form autoComplete="off" onSubmit={event => {
        event.preventDefault();
        configure(new FormData(event.currentTarget));
      }}>
        <label>Anbieterfreigabe<input placeholder="REVIEW-123" pattern="REVIEW-[A-Za-z0-9]+" required name="approval" maxLength={72} /></label>
        <label>Prüfung der Rechtsgrundlage<input placeholder="BASIS-123" pattern="BASIS-[A-Za-z0-9]+" required name="basis" maxLength={72} /></label>
        <label>Aufbewahrung in Tagen<input type="number" min={1} max={30} name="days" required /></label>
        <button className="craft-action" disabled={busy}>Testadapter aktivieren</button>
      </form>}
    </>}
  </Panel>;
}

export function ActivityPanel({ initial, leave, ...props }: SalesProps & {
  readonly initial: Workspace; readonly leave: () => void;
}) {
  const [view, setView] = useState(initial);
  const [version, setVersion] = useState(0);
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => { heading.current?.focus(); }, [view]);
  function open(area: Area) {
    void props.run(async () => { setView(await loadArea(props, area)); setVersion(value => value + 1); }, areas[area] + ' geladen.');
  }
  return <>
    <div className="tenant-row">
      <button className="craft-link" disabled={props.busy} onClick={leave}>Zurück zum Kunden</button>
      <button className="craft-link" disabled={props.busy} onClick={() => open(view.area)}>Ansicht aktualisieren</button>
    </div>
    <div className="org-unit">
      <small>{props.customer.number}{props.customer.archived ? ' · Archiviert' : ''}</small>
      <h2 tabIndex={-1} ref={heading}>{props.customer.name}</h2>
    </div>
    <nav className="org-actions sales-nav" aria-label="Kundenaktivitäten">
      {sections.filter(area => props.rights[area]).map(area =>
        <button key={area} type="button" className="craft-action"
          aria-pressed={area === view.area} disabled={props.busy} onClick={() => open(area)}>{areas[area]}</button>)}
    </nav>
    {view.area === 'readHistory' && <Timeline key={version} {...props} first={view.first} />}
    {view.area === 'readInternalTasks' && <InternalTasks key={version} {...props} first={view.first} />}
    {view.area === 'readNotes' && <ConversationNotes key={version} {...props} first={view.first} />}
    {view.area === 'readPrices' && <TermsPanel key={version} {...props} first={view.first} />}
    {view.area === 'readPipeline' && <Pipeline key={version} {...props} first={view.first} />}
    {view.area === 'readFeedback' && <Satisfaction key={version} {...props} first={view.first} />}
    {view.area === 'checkCredit' && <CreditPanel key={version} {...props} first={view.first} />}
  </>;
}
