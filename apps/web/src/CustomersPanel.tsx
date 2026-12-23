import { useEffect, useRef, useState, type FormEvent } from 'react';
import { ArrowLeft, ArrowUpRight, Building2, ContactRound, ListFilter, MapPin, Pencil, Plus, RefreshCw, Search, UsersRound,
  Warehouse, Waypoints } from 'lucide-react';
import { EmptyState, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { ActivityPanel } from './ActivityPanel';
import { ConsolidationPanel } from './ConsolidationPanel';
import { loadArea, sections, type Workspace } from './sales';
import { PropertyPanel, type PropertyPage } from './PropertyPanel';
import type { ProtectedApi } from './SignInPanel';
import { AddressBook, type AddressBookView } from './AddressBook';
import { ContactEditor, ContactSummary, CustomerEditor } from './CustomerEditor';
import type { CrmSeriesView } from './CrmSeriesSettings';
import { customerKinds, type Contact, type CrmControls, type CustomerDetail, type CustomerPage } from './customers';

type Filter = { term: string; kind: string; archived: boolean };
const emptyFilter: Filter = { term: '', kind: '', archived: false };

export function CustomersPanel({ api, busy, run, first, selected, kind, clear, preview, file }: CrmControls & {
  readonly preview: ProtectedApi;
  readonly file: (path: string) => Promise<Blob>;
  readonly first: CustomerPage;
  readonly selected?: CustomerDetail;
  readonly kind?: string;
  readonly clear: () => void;
}) {
  const [page, setPage] = useState(first);
  const [filter, setFilter] = useState({ ...emptyFilter, kind: kind ?? '' });
  const [detail, setDetail] = useState(selected);
  const [activity, setActivity] = useState<Workspace>();
  const [book, setBook] = useState<AddressBookView>();
  const [properties, setProperties] = useState<PropertyPage>();
  const [contact, setContact] = useState<Contact>();
  const [editing, setEditing] = useState(false);
  const [numberSeries, setNumberSeries] = useState<CrmSeriesView>();
  const [editorLoading, setEditorLoading] = useState(false);
  const editorGeneration = useRef(0);
  const [confirm, setConfirm] = useState(false);
  const heading = useRef<HTMLDivElement>(null);
  const current = detail?.customer;
  const firstArea = detail && sections.find(key => detail.rights.activity[key]);

  useEffect(() => {
    const title = heading.current?.querySelector('h2');
    if (title) { title.tabIndex = -1; title.focus(); }
  }, [current?.id, editing, numberSeries, contact?.id, book?.customerId, properties, activity]);

  useEffect(() => () => { editorGeneration.current++; }, []);

  function select(next?: CustomerDetail) {
    setDetail(next);
    setActivity(undefined);
    setBook(undefined);
    setProperties(undefined);
    editorGeneration.current++;
    setEditing(false);
    setNumberSeries(undefined);
    setEditorLoading(false);
    setContact(undefined);
    setConfirm(false);
  }

  function search(next: Filter, more = false) {
    void run(async () => {
      const result = await api<CustomerPage>('/customers/search', 'POST', {
        term: next.term, kind: next.kind || undefined, archived: next.archived, after: more ? page.next : undefined
      });
      setFilter(next);
      setPage(more ? { ...result, items: [...page.items, ...result.items] } : result);
      select();
    }, 'Kundenliste geladen.');
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    search({ term: String(data.get('term')), kind: String(data.get('kind')), archived: data.get('stock') === 'archived' });
  }

  function open(id: string) {
    void run(async () => select(await api<CustomerDetail>('/customers/' + id)), 'Kundenprofil geladen.');
  }

  function openEditor() {
    if (busy) return;
    clear();
    const generation = ++editorGeneration.current;
    // Switch views immediately: the search filter also has a Kundenart field.
    // It must never remain interactive while the editor's authoritative mode loads.
    setEditing(true);
    setNumberSeries(undefined);
    setEditorLoading(true);
    void run(async () => {
      try {
        const series = await api<CrmSeriesView>('/number-series/customer');
        if (generation === editorGeneration.current) setNumberSeries(series);
      } catch (reason) {
        // A cancelled or superseded view cannot reopen or report a stale load.
        // Authentication/authorization failures still reach the normal handler.
        if (generation === editorGeneration.current || reason === 401 || reason === 403) throw reason;
      } finally {
        if (generation === editorGeneration.current) setEditorLoading(false);
      }
    }, '');
  }

  function archive() {
    if (!current) return;
    if (!current.archived && !confirm) { clear(); setConfirm(true); return; }
    void run(async () => select(await api<CustomerDetail>('/customers/' + current.id + '/archive', 'PUT', {
      revision: current.revision, archived: !current.archived
    })), current.archived ? 'Kunde reaktiviert.' : 'Kunde archiviert.');
  }

  const controls = { api, busy, run, file, addresses: !!detail?.rights.readAddresses, cancel: () => { clear(); select(detail); }, saved: select };

  return <div ref={heading} className="crm-stack">
    {activity && current && detail ? <ActivityPanel {...controls} source={preview} customer={current}
      rights={detail.rights.activity} initial={activity} leave={() => open(current.id)} /> :
      properties && current ? <PropertyPanel {...controls} preview={preview} first={properties} clear={clear}
      customer={current} leave={() => open(current.id)} /> :
      book && current ? <AddressBook {...controls} customer={current} view={book} clear={clear}
      update={setBook} leave={() => open(current.id)} /> :
      editing ? (numberSeries ? <CustomerEditor {...controls} detail={detail} rights={detail?.rights ?? page.rights} numberSeries={numberSeries} /> :
        <Panel titleId="customer-editor-loading" title={current ? 'Kunde bearbeiten' : 'Kunde anlegen'} icon={ContactRound}>
          {editorLoading ? <p role="status">Kundennummernmodus wird geladen …</p> :
            <p>Der Kundennummernmodus konnte nicht geladen werden. Ohne aktuellen Stand ist keine Kundenanlage oder Änderung möglich.</p>}
          <div className="org-actions">
            {!editorLoading && <button type="button" className="craft-action primary" disabled={busy} onClick={openEditor}>Erneut versuchen</button>}
            <button type="button" className="craft-action" onClick={controls.cancel}>Abbrechen</button>
          </div>
        </Panel>) :
      contact && detail ? <ContactEditor {...controls} person={contact} detail={detail} /> :
      current && detail ? <>
        <div className="record-tools">
          <button type="button" className="craft-link" disabled={busy} onClick={() => search(filter)}>
            <ArrowLeft size={17} aria-hidden="true" />Zur Kundenliste
          </button>
          <button type="button" className="craft-link" disabled={busy} onClick={() => open(current.id)}>
            <RefreshCw size={16} aria-hidden="true" />Profil aktualisieren
          </button>
        </div>
        <div className="work-pair">
          <Panel titleId="customer-profile" title={current.name} icon={current.kind === 'business' ? Building2 : ContactRound}>
            <dl className="crm-facts">
              <div><dt>Kundennummer</dt><dd>{current.number}</dd></div>
              <div><dt>Kundenart</dt><dd>{customerKinds[current.kind]}</dd></div>
              <div><dt>Bestand</dt><dd><Tag tone={current.archived ? 'neutral' : 'success'}>
                {current.archived ? 'Archiviert' : 'Aktiv'}
              </Tag></dd></div>
            </dl>
            {!confirm && (firstArea || detail.rights.properties.read || detail.rights.readAddresses) &&
              <div className="record-paths">
                {firstArea && <button type="button" disabled={busy} onClick={() => void run(async () =>
                  setActivity(await loadArea({ ...controls, customer: current, rights: detail.rights.activity, source: preview }, firstArea)),
                'Kundenaktivitäten geladen.')}>
                  <Waypoints size={18} aria-hidden="true" />Aktivitäten und Vertrieb<ArrowUpRight size={16} aria-hidden="true" />
                </button>}
                {detail.rights.properties.read && <button type="button" disabled={busy} onClick={() => void run(async () =>
                  setProperties(await api<PropertyPage>('/customers/' + current.id + '/properties')), 'Objektliste geladen.')}>
                  <Warehouse size={18} aria-hidden="true" />Immobilien<ArrowUpRight size={16} aria-hidden="true" />
                </button>}
                {detail.rights.readAddresses && <button type="button" disabled={busy} onClick={() => void run(async () =>
                  setBook(await api<AddressBookView>('/customers/' + current.id + '/addresses')), 'Adressen und Rollen geladen.')}>
                  <MapPin size={18} aria-hidden="true" />Adressen und Geschäftsrollen<ArrowUpRight size={16} aria-hidden="true" />
                </button>}
              </div>}
            {detail.rights.editCustomers && !detail.mergedInto && <div className="org-actions">
              {!current.archived && !confirm && <button className="craft-action primary" disabled={busy}
                onClick={openEditor}><Pencil size={16} aria-hidden="true" />Kunde bearbeiten</button>}
              {confirm && <p>Der Kunde wechselt ins Archiv. Seine Kontaktdaten und Zuordnungen bleiben erhalten.</p>}
              <button className="craft-action" disabled={busy} onClick={archive}>
                {current.archived ? 'Kunde reaktivieren' : confirm ? 'Archivierung bestätigen' : 'Kunde archivieren'}
              </button>
              {confirm && <button className="craft-action" disabled={busy} onClick={() => setConfirm(false)}>Abbrechen</button>}
            </div>}
          </Panel>
          {(detail.contacts || !confirm) && <div className="workspace-stack">
            {detail.contacts && <Panel titleId="customer-contacts" title="Ansprechpartner" icon={UsersRound}>
              {!detail.contacts.length ? <EmptyState icon={ContactRound}>Es sind noch keine Kontakte zugeordnet.</EmptyState> :
                <ul className="contact-list">{detail.contacts.map(person => <li className="tenant-row" key={person.id}>
                  <ContactSummary person={person} />
                  {detail.rights.editContacts && !current.archived && !confirm && <button className="craft-action" disabled={busy}
                    aria-label={'Kontakt bearbeiten: ' + person.name} onClick={() => { clear(); setContact(person); }}>
                    Kontakt bearbeiten
                  </button>}
                </li>)}</ul>}
            </Panel>}
            {!confirm && <ConsolidationPanel key={current.id + ':' + current.revision} {...controls} detail={detail} open={open} />}
          </div>}
        </div>
      </> : <>
        <Panel titleId="customer-search" title="Kunden finden" icon={ListFilter}>
          <form onSubmit={submit} autoComplete="off" className="crm-search">
            <label>Name oder Nummer<input type="search" maxLength={160} name="term" placeholder="Kundenname oder Kundennummer" defaultValue={filter.term} /></label>
            <label>Kundenart<select name="kind" defaultValue={filter.kind}>
              <option value="">Alle Arten</option>
              {Object.entries(customerKinds).map(([key, name]) => <option key={key} value={key}>{name}</option>)}
            </select></label>
            <label>Bestand<select name="stock" defaultValue={filter.archived ? 'archived' : 'active'}>
              <option value="active">Aktiv</option><option value="archived">Archiviert</option>
            </select></label>
            <button type="submit" className="craft-action" disabled={busy}><Search size={16} aria-hidden="true" />Suchen</button>
          </form>
        </Panel>
        <Panel titleId="customer-list" title={filter.archived ? 'Archivierte Kunden' : 'Aktive Kunden'} icon={UsersRound}
          caption={page.items.length + (page.items.length === 1 ? ' Eintrag' : ' Einträge') + ' geladen'}
          actions={page.rights.editCustomers && <button type="button" className="craft-action primary" disabled={busy}
            onClick={openEditor}><Plus size={17} aria-hidden="true" />Kunde anlegen</button>}>
          {!page.items.length ? <EmptyState icon={ContactRound}>{filter.kind || filter.term || filter.archived
            ? 'Für diese Auswahl gibt es keine Treffer.' : 'Im aktiven Kundenstamm gibt es noch keine Einträge.'}</EmptyState> :
            <RecordTable entries={page.items} rowKey={row => row.id} caption="Kunden im gewählten Bestand" columns={[
              { label: 'Kunde', size: 'wide', render: row => <button type="button" className="record-link" disabled={busy}
                onClick={() => open(row.id)}>
                {row.kind === 'business' ? <Building2 size={17} aria-hidden="true" /> : <ContactRound size={17} aria-hidden="true" />}
                {row.name}
              </button> },
              { label: 'Kundennummer', render: row => row.number },
              { label: 'Kundenart', render: row => customerKinds[row.kind] },
              { label: 'Bestand', render: row => <Tag tone={row.archived ? 'neutral' : 'success'}>
                {row.archived ? 'Archiviert' : 'Aktiv'}
              </Tag> },
            ]} />}
          {page.next && <div><button className="craft-action" disabled={busy}
            onClick={() => search(filter, true)}>Weitere Kunden laden</button></div>}
        </Panel>
      </>}
  </div>;
}
