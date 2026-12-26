import { FolderOpen } from 'lucide-react';
import { useRef, useState, type FormEvent } from 'react';
import { EmptyState, Panel } from './design';
import { entryName, extended, values, type CatalogControls, type Entry, type Page } from './catalog';
import type { Customer, CustomerPage } from './customers';
import type { Folder } from './documents';
import { ProjectNumberEntry, projectInput, useProjectEntry } from './ProjectNumberEntry';

type Projects = Page<Entry> & { companies: { id: string; name: string }[]; edit: boolean };
type Props = CatalogControls & { choose: (folder: Folder) => void; cancel: () => void; equipment: boolean };

function Choices({ label, list, selected, busy, onSelect, more }: {
  label: string; list: Page<Entry>; selected: string; busy: boolean;
  onSelect: (id: string) => void; more: (cursor: string) => void;
}) {
  return <div className="crm-lookup">
    <label>{label}<select disabled={busy} value={selected} onChange={event => onSelect(event.target.value)}>
      <option value="">Ohne Zuordnung</option>
      {list.items.map(item => <option value={item.id} key={item.id}>{entryName(item)}</option>)}
    </select></label>
    {list.next && <button className="craft-link" disabled={busy}
      onClick={() => more(list.next!)}>Weitere laden · {label}</button>}
  </div>;
}

export function DocumentFolders({ api, run, clear, busy, choose, cancel, equipment }: Props) {
  const [customers, setCustomers] = useState<CustomerPage>();
  const [filter, setFilter] = useState('');
  const [customer, setCustomer] = useState<Customer>();
  const [projects, setProjects] = useState<Projects>();
  const [properties, setProperties] = useState<Page<Entry>>();
  const [assets, setAssets] = useState<Page<Entry>>();
  const [project, setProject] = useState('');
  const [property, setProperty] = useState('');
  const [asset, setAsset] = useState('');
  const [creating, setCreating] = useState(false);
  const projectRequest = useRef('');
  const entry = useProjectEntry(api, run);

  const projectPath = (row: Entry) => '/projects/customers/' + row.id + '/projects';
  const propertyPath = (row: Entry) => '/crm/customers/' + row.id + '/properties';

  function search(term: string, after?: string) {
    void run(async () => {
      const result = await api<CustomerPage>('/crm/customers/search', 'POST', { term: term || undefined, after });
      setCustomers(after && customers ? { ...result, ...extended(customers, result) } : result);
      setFilter(term);
    }, 'Kunden geladen.');
  }
  function select(row: Customer) {
    void run(async () => {
      const rights = customers!.rights;
      const [sites, records] = await Promise.all([
        rights.properties.read ? api<Page<Entry>>(propertyPath(row)) : undefined,
        rights.activity.readProjects ? api<Projects>(projectPath(row)) : undefined
      ]);
      setCustomer(row); setProjects(records); setProperties(sites);
      setProject(''); setProperty(''); setAssets(undefined); setAsset(''); setCreating(false);
    }, 'Mappen geladen.');
  }
  function selectSite(id: string) {
    setProperty(id); setAsset(''); setAssets(undefined);
    if (id && equipment) loadAssets(id);
  }
  function loadAssets(id: string, after?: string) {
    void run(async () => {
      const page = await api<Page<Entry>>('/assets/equipment?propertyId=' + id + (after ? '&after=' + after : ''));
      setAssets(after && assets ? extended(assets, page) : page);
    }, 'Anlagen geladen.');
  }
  function add(event: FormEvent<HTMLFormElement>) {
    const get = values(event);
    if (!projects || !customer || !entry.ready || entry.choice?.company !== get('company')) return;
    void run(async () => {
      projectRequest.current ||= crypto.randomUUID();
      const row = await api<Entry>(projectPath(customer), 'POST',
        projectInput(entry.choice!, get('name'), get('number'), projectRequest.current));
      setProjects({ ...projects, items: [row, ...projects.items] });
      setCreating(false); setProject(row.id);
    }, 'Projekt angelegt.');
  }
  function confirm() {
    if (!customer) return;
    const names = [entryName(customer)];
    for (const [source, id] of [[projects, project], [properties, property], [assets, asset]] as const) {
      const row = source?.items.find(i => i.id === id);
      if (row) names.push(entryName(row));
    }
    choose({ name: names.join(' / '), links: { customerId: customer.id,
      projectId: project || undefined, propertyId: property || undefined, equipmentId: asset || undefined } });
  }

  return <Panel icon={FolderOpen} titleId="document-folders" title="Mappe auswählen">
    {!customer ? <>
      <form className="crm-lookup" onSubmit={event => search(values(event)('term').trim())}>
        <label>Kundenname oder Nummer<input name="term" maxLength={160} defaultValue={filter} /></label>
        <button className="craft-action" disabled={busy}>Kunden suchen</button>
      </form>
      {customers && (customers.items.length > 0 ? <ul className="choice-list">{customers.items.map(row => <li key={row.id}>
        <button type="button" disabled={busy} onClick={() => select(row)}>
          <FolderOpen size={18} aria-hidden="true" /><span>{entryName(row)}</span>
        </button>
      </li>)}</ul> : <EmptyState>Keine aktiven Kunden gefunden.</EmptyState>)}
      {customers?.next && <button className="craft-link" disabled={busy}
        onClick={() => search(filter, customers.next!)}>Weitere Kunden</button>}
    </> : <>
      <strong>{entryName(customer)}</strong>
      <button className="craft-link" disabled={busy} onClick={() => { clear(); setCustomer(undefined); }}>Kunde wechseln</button>
      <p>Ohne weitere Auswahl öffnen Sie die Kundenmappe. Jede zusätzliche Auswahl grenzt den Inhalt weiter ein.</p>
      <div className="work-pair">
        <div className="workspace-stack">
          {projects && <Choices label="Projekt" list={projects} busy={busy} selected={project} onSelect={setProject}
            more={cursor => void run(async () => {
              const next = await api<Projects>(projectPath(customer) + '?after=' + cursor);
              setProjects({ ...next, ...extended(projects, next) });
            }, 'Weitere Projekte geladen.')} />}
          {projects?.edit && projects.companies.length > 0 && (creating ?
            <form className="crm-stack" onSubmit={add} onChange={() => { projectRequest.current = ''; }}>
              <div className="crm-fields">
                <label>Gesellschaft<select required name="company" disabled={busy} onChange={e => entry.load(e.target.value)}>
                  {projects.companies.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
                </select></label>
                <ProjectNumberEntry entry={entry} busy={busy} />
                <label>Projektname<input maxLength={160} required name="name" /></label>
              </div>
              <div className="org-actions">
                <button className="craft-action" disabled={busy || !entry.ready}>Projekt speichern</button>
                <button className="craft-link" type="button" disabled={busy} onClick={() => setCreating(false)}>Zur Auswahl</button>
              </div>
            </form> : <button className="craft-link" disabled={busy}
              onClick={() => { projectRequest.current = ''; entry.load(projects.companies[0].id); setCreating(true); }}>Projekt anlegen</button>)}
          {projects?.edit && !projects.companies.length && <p>Zum Anlegen eines Projekts ist eine zugängliche Gesellschaft erforderlich.</p>}
        </div>
        <div className="workspace-stack">
          {properties && <Choices label="Objekt" list={properties} busy={busy} selected={property} onSelect={selectSite}
            more={cursor => void run(async () => setProperties(extended(properties,
              await api<Page<Entry>>(propertyPath(customer) + '?after=' + cursor))), 'Weitere Objekte geladen.')} />}
          {assets && <Choices label="Anlage" list={assets} busy={busy} selected={asset} onSelect={setAsset}
            more={cursor => loadAssets(property, cursor)} />}
        </div>
      </div>
      <button className="craft-action primary" disabled={busy || creating} onClick={confirm}>Mappe öffnen</button>
    </>}
    <button className="craft-link" disabled={busy} onClick={cancel}>Abbrechen</button>
  </Panel>;
}
