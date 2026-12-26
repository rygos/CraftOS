import { FileText, History, NotebookPen, UserRoundCheck } from 'lucide-react';
import { useRef, useState, type FormEvent } from 'react';
import { Panel } from './design';
import { GrantForm, OrderLetter, type Confirmation, type Grant } from './OrderLetter';
import { AssignMessage } from './MessageTasks';
import { OrderBasis } from './OrderBasis';
import { OrderNumberEntry, orderInput, useOrderEntry } from './OrderNumberEntry';
import type { Conversion } from './orderBasis';
import { field, pathFor, portalCustomer, when, type Entry, type Feed, type Note, type SalesProps } from './sales';

const changes: Record<string, string> = {
  'customer.created': 'Kunde angelegt', 'customer.updated': 'Kundenprofil geändert',
  'customer.archived': 'Kunde archiviert', 'customer.restored': 'Kunde reaktiviert',
  'customer.address_added': 'Adresse hinzugefügt', 'customer.address_changed': 'Adresse geändert',
  'customer.destinations_changed': 'Adressauswahl oder Geschäftsrollen geändert'
};
const kinds = { customer: 'Kundenprofil', order: 'Auftrag', message: 'Nachricht', note: 'Gesprächsnotiz' };
type Order = { fromQuote?: boolean; id: string; number: string; title: string; occurredAt: string };
type Original = { messageId?: string; title: string; text: string; active?: Order; grants?: Grant[] };

export function Timeline({ api, file, addresses, customer, rights, source, busy, run, first }: SalesProps & { readonly first: Feed }) {
  const [feed, setFeed] = useState(first);
  const [editor, setEditor] = useState<'order' | 'message'>();
  const [letter, setLetter] = useState<Confirmation>();
  const [basis, setBasis] = useState<Conversion>();
  const [original, setOriginal] = useState<Original>();
  const requestId = useRef('');
  const numbers = useOrderEntry(source, run);
  const activity = pathFor(customer.id) + '/activity';
  const orders = '/projects' + pathFor(customer.id) + '/orders';
  const messages = '/communication' + pathFor(customer.id) + '/messages';
  const releases = (id: string) => portalCustomer(customer.id) + '/orders/' + id + '/grants';

  async function show(entry: Entry) {
    if (entry.kind === 'message') {
      const row = await source<{ message: { subject: string; private: boolean }; body: string }>(messages + '/' + entry.id);
      setOriginal({ messageId: entry.id, title: row.message.subject + (row.message.private ? ' · Privat' : ''), text: row.body });
    } else if (entry.kind === 'note') {
      const row = await api<Note>(pathFor(customer.id) + '/notes/' + entry.id);
      setOriginal({ title: row.private ? 'Private Gesprächsnotiz' : 'Gesprächsnotiz im Team', text: row.body });
    } else if (entry.kind === 'order') {
      const row = await source<Order>(orders + '/' + entry.id);
      const grants = rights.shareCase ? await source<Grant[]>(releases(row.id)) : undefined;
      setOriginal({ title: 'Auftrag ' + row.number, text: row.title, active: row, grants });
    }
  }

  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const company = field(data, 'company');
    if (editor === 'order' && (!numbers.ready || numbers.choice?.company !== company)) return;
    void run(async () => {
      if (editor === 'order') {
        requestId.current ||= crypto.randomUUID();
        await source(orders, 'POST', orderInput(numbers.choice!, data, field(data, 'title'), requestId.current));
      } else {
        requestId.current ||= crypto.randomUUID();
        await source(messages, 'POST', {
          companyId: company === 'tenant' ? null : company, requestId: requestId.current, subject: field(data, 'subject'),
          body: String(data.get('body')), private: field(data, 'scope') === 'private'
        });
      }
      setFeed(await api<Feed>(activity));
      setEditor(undefined);
      requestId.current = '';
    }, editor === 'order' ? 'Auftrag erfasst.' : 'Nachricht dokumentiert.');
  }

  if (editor) return <Panel icon={NotebookPen} titleId="activity-editor" title={editor === 'order' ? 'Auftrag erfassen' : 'Nachricht dokumentieren'}>
    <form onSubmit={save} autoComplete="off" onChange={() => { requestId.current = ''; }}>
      <label>Geltungsbereich<select name="company" required defaultValue="" disabled={busy}
        onChange={event => { if (editor === 'order') numbers.load(event.target.value); }}>
        <option value="" disabled>Bitte auswählen</option>
        {editor === 'message' && rights.editTenantMessages && <option value="tenant">Gesamter Mandant</option>}
        {feed.companies.map(c => <option value={c.id} key={c.id}>{c.name}</option>)}
      </select></label>
      {editor === 'order' ? <>
        <OrderNumberEntry choice={numbers.choice} busy={busy} />
        <label>Auftragstitel<input name="title" maxLength={160} required /></label>
      </> : <>
        <label>Betreff<input name="subject" required maxLength={160} /></label>
        <label>Sichtbarkeit<select name="scope"><option value="private">Nur ich</option><option value="team">Berechtigtes Team</option></select></label>
        <label className="sales-wide">Nachrichteninhalt<textarea rows={4} name="body" maxLength={4096} required /></label>
        <p>Der Eintrag dokumentiert den Schriftwechsel. Es wird keine Nachricht versendet.</p>
      </>}
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy || (editor === 'order' && !numbers.ready)}>
          {editor === 'order' ? 'Auftrag speichern' : 'Nachricht speichern'}</button>
        <button type="button" className="craft-action" disabled={busy} onClick={() => setEditor(undefined)}>Abbrechen</button>
      </div>
    </form>
  </Panel>;

  if (letter) return <OrderLetter api={source} file={file} initial={letter} busy={busy} run={run}
    customerId={customer.id} archived={customer.archived} grants={original?.grants ?? []} back={() => {
      if (original?.active && original.grants) void run(async () => {
        setOriginal({ ...original, grants: await source<Grant[]>(releases(original.active!.id)) });
        setLetter(undefined);
      }, 'Auftrag geladen.');
      else setLetter(undefined);
    }} />;
  if (basis) return <OrderBasis current={basis} busy={busy} back={() => setBasis(undefined)} />;
  if (original) {
    const order = original.active;
    async function update(url: string, method: string, data?: object) {
      if (!original || !order) return;
      await source(url, method, data);
      setOriginal({ ...original, grants: await source<Grant[]>(releases(order.id)) });
    }
    return <div className="work-pair">
      <Panel icon={FileText} titleId="activity-original" title={original.title}>
        <p className="sales-text">{original.text}</p>
        <div className="org-actions">
          <button className="craft-link" disabled={busy} onClick={() => setOriginal(undefined)}>Zur Historie</button>
          {order && addresses && <button className="craft-action" disabled={busy} onClick={() => void run(async () =>
            setLetter(await source<Confirmation>(orders + '/' + order.id + '/confirmation')),
          'Auftragsbestätigung geladen.')}>Auftragsbestätigung</button>}
          {order?.fromQuote && <button className="craft-action" disabled={busy} onClick={() => void run(async () =>
            setBasis(await source<Conversion>(orders + '/' + order.id + '/basis')),
          'Auftragsgrundlage geladen.')}>Auftragsgrundlage öffnen</button>}
        </div>
      </Panel>
      {original.messageId && rights.editInternalTasks && !customer.archived &&
        <AssignMessage message={messages + '/' + original.messageId} source={source} run={run} busy={busy} />}
      {order && original.grants && <Panel icon={UserRoundCheck} titleId="order-releases" title="Freigaben im Kundenportal">
        <p>Nur das ausgewählte Konto sieht die freigegebene Vorgangsbezeichnung. Teilen Sie die Mandanten-ID separat mit.</p>
        {original.grants.length > 0 && <ul>{original.grants.map(g => <li key={g.id} className="tenant-row">
          <div className="org-unit"><strong>{g.label}</strong><small>{g.userId} · {when(g.sharedAt)}</small>
            {g.confirmationSentAt && <small>Bestätigung bereitgestellt am {when(g.confirmationSentAt)}</small>}</div>
          <button className="craft-action" disabled={busy} aria-label={'Freigabe aufheben für ' + g.userId}
            onClick={() => void run(() => update(releases(order.id) + '/' + g.id, 'DELETE'), 'Freigabe aufgehoben.')}>Freigabe aufheben</button>
        </li>)}</ul>}
        {!customer.archived && <GrantForm busy={busy} run={run}
          share={data => update(releases(order.id), 'POST', data)} />}
      </Panel>}
    </div>;
  }

  function more() {
    if (!feed.next) return;
    const search = new URLSearchParams({ ...feed.next, beforeRevision: String(feed.next.beforeRevision) });
    void run(async () => {
      const result = await api<Feed>(activity + '?' + search.toString());
      setFeed({ ...result, events: [...feed.events, ...result.events] });
    }, 'Weitere Einträge geladen.');
  }

  return <Panel icon={History} titleId="activity-history" title="Kundenhistorie">
    <div className="tenant-row">
      <span className="crm-muted">{feed.events.length} von {feed.total} Einträgen · Ortszeit dieses Geräts</span>
      <div className="org-actions">
        {!customer.archived && rights.editOrders && feed.companies.length > 0 &&
          <button className="craft-action" disabled={busy}
            onClick={() => { numbers.load(''); setEditor('order'); }}>Auftrag erfassen</button>}
        {!customer.archived && rights.editMessages && (rights.editTenantMessages || feed.companies.length > 0) &&
          <button className="craft-action" disabled={busy} onClick={() => setEditor('message')}>Nachricht dokumentieren</button>}
      </div>
    </div>
    {!customer.archived && rights.editOrders && !feed.companies.length && <p>Für einen Auftrag benötigen Sie Zugriff auf eine Gesellschaft.</p>}
    <ul className="sales-log">{feed.events.map(e => {
      const label = e.kind === 'customer' ? changes[e.title] ?? 'Profiländerung' :
        e.kind === 'note' ? e.title === 'private' ? 'Private Notiz' : 'Teamnotiz' : e.title;
      const company = feed.companies.find(c => c.id === e.companyId);
      return <li className="tenant-row" key={e.kind + e.id + e.revision}>
        <div className="org-unit">
          <small><time dateTime={e.at}>{when(e.at)}</time> · {kinds[e.kind]}{company ? ' · ' + company.name : ''}</small>
          {e.kind === 'customer' ? <strong>{label}</strong> :
            <button className="craft-link" disabled={busy} onClick={() => void run(() => show(e), 'Original geladen.')}>{label}</button>}
        </div>
      </li>;
    })}</ul>
    {feed.next && <div><button className="craft-action" disabled={busy} onClick={more}>Ältere Einträge</button></div>}
  </Panel>;
}
