import { Building2, CircleAlert, ClipboardList, Link2, Network, Warehouse } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { RecordTable } from './RecordTable';
import { EmptyState, Panel } from './design';
import type { CrmControls, Customer, CustomerPage, PropertyRights } from './customers';
import type { ProtectedApi } from './SignInPanel';
import type { CrmSeriesView } from './CrmSeriesSettings';

type Estate = {
  id: string; customerId: string; number: string; name: string; revision: number; archived: boolean;
};
type NodeKind = 'building' | 'floor' | 'room';
type Entry = { id: string; parentId: string | null; kind: NodeKind; name: string };
type RelationRole = 'owner' | 'tenant' | 'manager';
type Relation = {
  id: string; role: RelationRole; customerId: string; name: string; number: string; since: string; until: string | null;
};
type PropertyView = { property: Estate; customerName: string; nodes: Entry[]; rights: PropertyRights; relations?: Relation[] };
export type PropertyPage = { items: Estate[]; next: string | null; rights: PropertyRights };
type Editor = { mode: 'create'; series: CrmSeriesView; requestId: string } | { mode: 'rename' | 'archive' | 'relations' } |
  { mode: 'add'; kind: NodeKind; parent?: Entry } | { mode: 'edit' | 'remove'; node: Entry };
type Props = CrmControls & {
  readonly customer: Customer;
  readonly first: PropertyPage;
  readonly preview: ProtectedApi;
  readonly leave: () => void;
  readonly clear: () => void;
};
const levels = { building: 'Gebäude', floor: 'Geschoss', room: 'Raum' };
const roles = { owner: 'Eigentümer', tenant: 'Mieter', manager: 'Hausverwaltung' };

function Structure({ entries, parent, edit, busy }: {
  readonly entries: Entry[];
  readonly parent?: Entry;
  readonly edit?: (editor: Editor) => void;
  readonly busy: boolean;
}) {
  const children = entries.filter(row => row.parentId === (parent?.id ?? null));
  if (!children.length) return null;
  return <ul className="property-tree">{children.map(row => {
    const next = row.kind === 'building' ? 'floor' : 'room';
    return <li key={row.id}>
      <div className="tenant-row">
        <div className="org-unit"><small>{levels[row.kind]}</small><strong>{row.name}</strong></div>
        {edit && <div className="org-actions">
          {row.kind !== 'room' && <button className="craft-link" disabled={busy}
            aria-label={levels[next] + ' hinzufügen: ' + row.name} onClick={() => edit({ mode: 'add', kind: next, parent: row })}>
            {levels[next]} hinzufügen
          </button>}
          <button className="craft-link" disabled={busy} aria-label={'Umbenennen: ' + row.name}
            onClick={() => edit({ mode: 'edit', node: row })}>Umbenennen</button>
          {!entries.some(item => item.parentId === row.id) && <button className="craft-link" disabled={busy}
            aria-label={'Entfernen: ' + row.name} onClick={() => edit({ mode: 'remove', node: row })}>Entfernen</button>}
        </div>}
      </div>
      <Structure entries={entries} parent={row} edit={edit} busy={busy} />
    </li>;
  })}</ul>;
}

function RelationList({ items }: { readonly items: Relation[] }) {
  const date = (iso: string) => iso.split('-').reverse().join('.');
  return <ul>{items.map(row => <li className="tenant-row" key={row.id}>
    <div className="org-unit"><small>{roles[row.role]} · {row.number}</small><strong>{row.name}</strong></div>
    <span>Ab {date(row.since)}{row.until ? ' bis vor ' + date(row.until) : ''}</span>
  </li>)}</ul>;
}

function RelationEditor({ busy, api, run, view, change, cancel }: CrmControls & {
  readonly view: PropertyView;
  readonly change: (data: object) => void;
  readonly cancel: () => void;
}) {
  const [role, setRole] = useState<RelationRole>('owner');
  const [target, setTarget] = useState<Customer>();
  const [end, setEnd] = useState(false);
  const [term, setTerm] = useState('');
  const [matches, setMatches] = useState<CustomerPage>();
  const current = view.relations?.find(row => row.role === role && !row.until);
  function search(after?: string) {
    void run(async () => setMatches(await api<CustomerPage>('/customers/search', 'POST', { term, after })),
      'Aktive Kunden geladen.');
  }
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!end && !target) return;
    change({ role, customerId: end ? null : target?.id, since: new FormData(event.currentTarget).get('since') });
  }
  return <Panel icon={Link2} titleId="relationship" title="Beziehung ändern">
    <p>{view.property.name} · Das neue Datum beendet die bisherige Beziehung dieser Rolle. Der Verlauf bleibt erhalten.</p>
    <form onSubmit={submit} autoComplete="off">
      <fieldset disabled={busy} className="crm-stack">
        <div className="crm-fields">
          <label>Objektrolle<select value={role} onChange={event => {
            setRole(event.target.value as RelationRole); setEnd(false); setTarget(undefined); setMatches(undefined); setTerm('');
          }}>{Object.entries(roles).map(([key, title]) => <option value={key} key={key}>{title}</option>)}</select></label>
          <label>{end ? 'Beenden zum' : 'Gültig ab'}<input type="date" name="since" required
            max={new Date().toISOString().slice(0, 10)} /></label>
        </div>
        {current && <div className="tenant-row"><p>Aktuell zugeordnet ist <strong>{current.name}</strong>.</p>
          <button type="button" className="craft-link" onClick={() => { setEnd(!end); setTarget(undefined); }}>
            {end ? 'Nachfolge zuordnen' : 'Ohne Nachfolge beenden'}
          </button></div>}
        {!end && <>
          <div className="crm-lookup">
            <label>Kunde suchen<input type="search" maxLength={160} value={term} onChange={event => {
              setTerm(event.target.value); setTarget(undefined); setMatches(undefined);
            }} onKeyDown={event => { if (event.key === 'Enter') { event.preventDefault(); search(); } }} /></label>
            <button type="button" className="craft-action" onClick={() => search()}>Kunden finden</button>
          </div>
          {matches && <div>
            {!matches.items.length && <p>Keine aktiven Kunden gefunden.</p>}
            <ul>{matches.items.map(item => <li className="tenant-row" key={item.id}>
              <span>{item.name} · {item.number}</span>
              {item.id === current?.customerId ? <span>Schon zugeordnet</span> :
                <button type="button" className="craft-action" aria-label={'Wählen: ' + item.name}
                  onClick={() => { setTarget(item); setMatches(undefined); }}>Wählen</button>}
            </li>)}</ul>
            {matches.next && <button type="button" className="craft-link" onClick={() => search(matches.next!)}>Weitere Kunden</button>}
          </div>}
          {target && <p>Gewählt wurde <strong>{target.name}</strong> · {target.number}.</p>}
        </>}
        <div className="org-actions">
          <button className="craft-action primary" disabled={!target && !end}>{end ? 'Beziehung beenden' : 'Beziehung speichern'}</button>
          <button type="button" className="craft-action" onClick={cancel}>Abbrechen</button>
        </div>
      </fieldset>
    </form>
  </Panel>;
}

export function PropertyPanel({ customer, first, api, preview, busy, run, leave, clear }: Props) {
  const [page, setPage] = useState(first);
  const [archived, setArchived] = useState(false);
  const [view, setView] = useState<PropertyView>();
  const [editor, setEditor] = useState<Editor>();
  const [label, setLabel] = useState('');
  const row = view?.property;
  const collection = '/customers/' + customer.id + '/properties';
  const base = '/properties/' + row?.id;
  const writable = !customer.archived && !row?.archived && view?.rights.edit;
  function edit(next?: Editor) { clear(); setEditor(next); setLabel(''); }
  function list(archive: boolean, after?: string) {
    void run(async () => {
      const result = await api<PropertyPage>(collection + '?archived=' + archive + (after ? '&after=' + after : ''));
      setPage(after ? { ...result, items: [...page.items, ...result.items] } : result);
      setView(undefined); setArchived(archive); setLabel(''); setEditor(undefined);
    }, 'Objektliste geladen.');
  }
  function request(path: string, method: string, body: object | undefined, success: string) {
    void run(async () => {
      const result = await api<PropertyView>(path, method, body && { ...body, revision: row?.revision });
      setView(result); setLabel(''); setEditor(undefined);
    }, success, 'Bitte Hierarchie, Bezeichnung und Datum prüfen. Das Datum darf nicht in der Zukunft liegen.');
  }
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = Object.fromEntries(new FormData(event.currentTarget));
    if (editor?.mode === 'create') request(collection, 'POST', { ...data, number: editor.series.mode === 'automatic' ? null : data.number,
      requestId: editor.requestId }, 'Immobilie angelegt.');
    if (editor?.mode === 'rename') request(base, 'PUT', data, 'Immobilie gespeichert.');
    if (editor?.mode === 'edit') request(base + '/nodes/' + editor.node.id, 'PUT', data, 'Eintrag gespeichert.');
    if (editor?.mode === 'add') request(base + '/nodes', 'POST',
      { ...data, parentId: editor.parent?.id, kind: editor.kind }, 'Eintrag gespeichert.');
  }
  function showReference(path: string) {
    if (!row) return;
    void run(async () => {
      const result = await preview<{ label: string }>(path, 'POST', { customerId: customer.id, propertyId: row.id });
      setLabel(result.label);
    }, 'Aktueller Objektbezug geladen.');
  }

  if (editor?.mode === 'relations' && view) return <RelationEditor {...{ api, busy, run, view }} cancel={() => edit()}
    change={data => request(base + '/relations', 'PUT', data, 'Beziehung gespeichert.')} />;
  if (editor?.mode === 'remove' || editor?.mode === 'archive') return <Panel icon={CircleAlert} titleId="estate-confirm"
    title={editor.mode === 'remove' ? 'Eintrag entfernen' : 'Immobilie archivieren'}>
    <p>{editor.mode === 'remove' ? 'Der leere Eintrag „' + editor.node.name + '“ wird dauerhaft entfernt.' :
      'Die Immobilie „' + row?.name + '“ wechselt mit ihrer Struktur und ihren Beziehungen ins Archiv.'}</p>
    <div className="org-actions">
      <button className="craft-action primary" disabled={busy} onClick={() => editor.mode === 'remove'
        ? request(base + '/nodes/' + editor.node.id + '?revision=' + row?.revision, 'DELETE', undefined, 'Eintrag entfernt.')
        : request(base + '/archive', 'PUT', { archived: true }, 'Immobilie archiviert.')}>Bestätigen</button>
      <button className="craft-action" disabled={busy} onClick={() => edit()}>Abbrechen</button>
    </div>
  </Panel>;
  if (editor) {
    const node = editor.mode === 'edit' || editor.mode === 'add';
    const title = editor.mode === 'create' ? 'Immobilie anlegen' : editor.mode === 'add' ?
      levels[editor.kind] + ' hinzufügen' : node ? 'Eintrag umbenennen' : 'Immobilie umbenennen';
    return <Panel icon={Building2} titleId="estate-editor" title={title}>
      <p>{row?.name ?? customer.name}{editor.mode === 'add' && editor.parent ? ' · ' + editor.parent.name : ''}</p>
      <form onSubmit={submit}>
        {editor.mode === 'create' && (editor.series.mode === 'automatic' ? <div><strong>Objektnummer</strong><p>Automatische Vergabe beim Speichern. {editor.series.example ? 'Unverbindliches Beispiel: ' + editor.series.example : 'Nummernkreis erschöpft.'}</p></div> : <label>Objektnummer<input name="number" maxLength={32} required disabled={busy}
          pattern="[A-Za-z0-9][A-Za-z0-9_.\-]{0,31}" /></label>)}
        <label>{node ? 'Bezeichnung' : 'Objektname'}<input name="name" disabled={busy} required maxLength={160}
          defaultValue={editor.mode === 'edit' ? editor.node.name : editor.mode === 'rename' ? row?.name : ''} /></label>
        <button className="craft-action primary" disabled={busy || editor.mode === 'create' && editor.series.mode === 'automatic' && !editor.series.example}>{node ? 'Eintrag speichern' : 'Immobilie speichern'}</button>
        <button type="button" className="craft-action" disabled={busy} onClick={() => edit()}>Abbrechen</button>
      </form>
    </Panel>;
  }
  if (!row || !view) return <>
    <div className="tenant-row">
      <button className="craft-link" disabled={busy} onClick={leave}>Zurück zum Kunden</button>
      <button className="craft-link" disabled={busy} onClick={() => list(!archived)}>
        {archived ? 'Aktive Immobilien' : 'Immobilienarchiv'}
      </button>
    </div>
    <Panel icon={Warehouse} titleId="property-list" title={archived ? 'Archivierte Immobilien' : 'Immobilien'}>
      <div className="tenant-row">
        <strong>{customer.name}</strong>
        {page.rights.edit && !customer.archived && !archived && <button className="craft-action primary" disabled={busy}
          onClick={() => void run(async () => edit({ mode: 'create', series: await api<CrmSeriesView>('/number-series/property'), requestId: crypto.randomUUID() }),
            'Objektnummernmodus geladen.')}>Immobilie anlegen</button>}
      </div>
      {!page.items.length ? <EmptyState icon={Warehouse}>Keine Immobilien in dieser Auswahl.</EmptyState> :
        <RecordTable entries={page.items} rowKey={item => item.id} caption="Immobilien des Kunden" columns={[
          { label: 'Objekt', render: item => <button type="button" className="record-link" disabled={busy}
            onClick={() => request('/properties/' + item.id, 'GET', undefined, 'Immobilie geladen.')}>
            <Building2 size={17} aria-hidden="true" />{item.name}
          </button> },
          { label: 'Objektnummer', render: item => item.number },
        ]} />}
      {page.next && <button className="craft-link" disabled={busy} onClick={() => list(archived, page.next!)}>Weitere Immobilien</button>}
    </Panel>
  </>;
  const active = view.relations?.filter(a => !a.until) ?? [];
  const history = view.relations?.filter(a => a.until) ?? [];
  return <>
    <div className="tenant-row">
      <button className="craft-link" disabled={busy} onClick={() => list(archived)}>Zur Objektliste</button>
      <button className="craft-link" disabled={busy} onClick={() => request(base, 'GET', undefined, 'Immobilie geladen.')}>Objekt aktualisieren</button>
    </div>
    <Panel icon={Warehouse} titleId="estate" title={row.name}>
      <p>{row.number} · {view.customerName} · {row.archived ? 'Archiviert' : 'Aktiv'}</p>
      {view.rights.edit && !customer.archived && <div className="org-actions">
        {writable && <button className="craft-action" disabled={busy} onClick={() => edit({ mode: 'rename' })}>Objekt umbenennen</button>}
        <button className="craft-action" disabled={busy} onClick={() => row.archived ?
          request(base + '/archive', 'PUT', { archived: false }, 'Immobilie reaktiviert.') : edit({ mode: 'archive' })}>
          {row.archived ? 'Immobilie reaktivieren' : 'Immobilie archivieren'}</button>
      </div>}
    </Panel>
    <div className="work-pair">
      <Panel icon={Network} titleId="property-structure" title="Gebäudestruktur">
        {writable && <div><button className="craft-action primary" disabled={busy}
          onClick={() => edit({ mode: 'add', kind: 'building' })}>Gebäude hinzufügen</button></div>}
        {!view.nodes.length && <p>Noch kein Gebäude erfasst.</p>}
        <Structure entries={view.nodes} edit={writable ? edit : undefined} busy={busy} />
      </Panel>
      {(view.relations || !row.archived && !customer.archived) && <div className="workspace-stack">
        {view.relations && <Panel icon={Link2} titleId="property-relations" title="Objektbeziehungen">
          {view.rights.editRelations && writable && <div><button className="craft-action" disabled={busy}
            onClick={() => edit({ mode: 'relations' })}>Beziehung ändern</button></div>}
          {active.length ? <RelationList items={active} /> : <p>Keine aktuellen Beziehungen.</p>}
          {history.length > 0 && <details><summary>Bisherige Beziehungen</summary><RelationList items={history} /></details>}
        </Panel>}
        {!row.archived && !customer.archived && <Panel icon={ClipboardList} titleId="property-context" title="Verwendung">
          <div className="org-actions">
            <button className="craft-action" disabled={busy} onClick={() => showReference('/sales/quotation-subject')}>Angebotsbetreff anzeigen</button>
            <button className="craft-action" disabled={busy} onClick={() => showReference('/field-service/visit-site')}>Einsatzort anzeigen</button>
          </div>
          {label && <p>{label}</p>}
        </Panel>}
      </div>}
    </div>
  </>;
}
