import { lazy, Suspense, useState } from 'react';
import { ClipboardList, FileCheck2, FileText, HardHat, Hash, Plus, Search } from 'lucide-react';
import type { ContractFile } from './contracts';
import { extended } from './catalog';
import { EmptyState, Panel, Tag } from './design';
import { OrderBasis } from './OrderBasis';
import type { Conversion } from './orderBasis';
import { OrderLetter, type Confirmation, type Grant } from './OrderLetter';
import { OrderSettings, projectSettingsPath, settingsPath, type NumberSettings } from './OrderSettings';
import { ProjectStart } from './ProjectStart';
import { ProjectWorkspace } from './ProjectWorkspace';
import { projectPath, orderPath, orderGrantPath, type ProjectControls, type ProjectFile,
  type ProjectIndex, type RegisterItem } from './projects';
import { RecordTable } from './RecordTable';
import { field, when, type Company } from './sales';
import './projects.css';

const ContractWorkspace = lazy(() => import('./ContractWorkspace').then(m => ({ default: m.ContractWorkspace })));

type View = { kind: 'new' } | { kind: 'setup'; company: Company; first: NumberSettings }
  | { kind: 'basis'; data: Conversion } | { kind: 'file'; data: ProjectFile; customer: string; archived: boolean }
  | { kind: 'contract'; data: ContractFile; item: RegisterItem; grants: Grant[]; basis?: Conversion }
  | { kind: 'letter'; copy: Confirmation; grants: Grant[]; item: RegisterItem };
type Filters = { term: string; company: string; orders: boolean };

export function ProjectPanel({ first, ...controls }: ProjectControls & { first: ProjectIndex }) {
  const { busy, api, clear, run } = controls;
  const [list, setList] = useState(first);
  const [view, setView] = useState<View>();
  const [filters, setFilters] = useState<Filters>({ term: '', company: '', orders: first.listingOrders });
  const [chosen, setChosen] = useState(first.companies.length === 1 ? first.companies[0].id : '');
  const orders = list.listingOrders;

  async function load(next: Filters, after?: string) {
    const params = new URLSearchParams({ orders: String(next.orders) });
    if (after) params.set('after', after);
    if (next.term) params.set('term', next.term);
    if (next.company) params.set('companyId', next.company);
    const entries = await api<ProjectIndex>('/projects/overview?' + params);
    setFilters(next);
    setList(after ? { ...entries, ...extended(list, entries) } : entries);
    setView(undefined);
  }
  const back = () => void run(() => load(filters), 'Verzeichnis aktualisiert.');
  function open(row: RegisterItem) {
    void run(async () => {
      if (!orders) {
        const data = await api<ProjectFile>(projectPath(row.customerId) + '/' + row.id + '/file');
        setView({ kind: 'file', data, customer: row.customer, archived: row.archived });
        return;
      }
      const copy = await api<Confirmation>(orderPath(row.customerId) + '/' + row.id + '/confirmation');
      const grants = list.share ? await api<Grant[]>(orderGrantPath(row.customerId, row.id)) : [];
      setView({ kind: 'letter', copy, grants, item: row });
    }, orders ? 'Auftragsbestätigung geladen.' : 'Projektakte geladen.');
  }
  function contract(item: RegisterItem) {
    void run(async () => {
      const path = orderPath(item.customerId) + '/' + item.id;
      const data = await api<ContractFile>(path + '/contract');
      const grants = data.rights.send && !item.archived ? await api<Grant[]>(orderGrantPath(item.customerId, item.id)) : [];
      const basis = item.fromQuote && !data.versions.length && data.rights.edit && !item.archived
        ? await api<Conversion>(path + '/basis') : undefined;
      setView({ kind: 'contract', item, data, grants, basis });
    }, 'Vertrag geladen.');
  }
  function configure(company: Company) {
    const path = orders ? settingsPath(company.id) : projectSettingsPath(company.id);
    void run(async () => setView({ kind: 'setup', company, first: await api<NumberSettings>(path) }),
      'Nummernkreis geladen.');
  }

  if (view?.kind === 'contract') return <Suspense fallback={<p role="status">Vertrag wird geladen …</p>}>
    <ContractWorkspace {...controls} initial={view.data} item={view.item} grants={view.grants} basis={view.basis} back={back} />
  </Suspense>;
  if (view?.kind === 'setup') return <OrderSettings {...controls} company={view.company} first={view.first}
    project={!orders} back={back} backLabel={orders ? 'Zu den Aufträgen' : 'Zu den Projekten'} />;
  if (view?.kind === 'letter') return <OrderLetter {...controls} customerId={view.item.customerId} archived={view.item.archived}
    initial={view.copy} grants={view.grants} back={back} />;
  if (view?.kind === 'basis') return <OrderBasis current={view.data} busy={busy} back={back} />;
  if (view?.kind === 'file') return <ProjectWorkspace {...controls} initial={view.data} customer={view.customer}
    archived={view.archived} back={back} />;
  if (view?.kind === 'new') return <ProjectStart {...controls} index={list} company={filters.company}
    cancel={() => { clear(); setView(undefined); }} saved={async (customer, id) => {
      if (orders) await load({ orders: true, company: '', term: '' });
      else {
        const data = await api<ProjectFile>(projectPath(customer.id) + '/' + id + '/file');
        setView({ kind: 'file', data, customer: customer.name, archived: false });
      }
    }} />;

  const canCreate = orders ? list.editOrders : list.edit;
  const admin = list.companies.find(c => c.id === chosen);
  return <div className="crm-stack project-area">
    {list.orders && list.projects && <div className="org-actions section-nav" role="group" aria-label="Verzeichnis">
      {[false, true].map(mode => <button key={String(mode)} type="button" className="craft-action" aria-pressed={mode === orders}
        disabled={busy} onClick={() => void run(() => load({ ...filters, orders: mode, term: '' }), 'Verzeichnis geladen.')}>
        {mode ? <ClipboardList size={17} aria-hidden="true" /> : <HardHat size={17} aria-hidden="true" />}
        {mode ? 'Aufträge' : 'Projekte'}
      </button>)}
    </div>}
    <Panel titleId="project-register" title={orders ? 'Auftragsverzeichnis' : 'Projektakten'} icon={orders ? ClipboardList : HardHat}
      caption={orders ? 'Verträge, Nachträge und Bestätigungen' : 'Projektleitung, Baustellen, Termine und Kosten'}
      actions={canCreate && list.companies.length > 0 && <button className="craft-action primary" disabled={busy}
        onClick={() => { clear(); setView({ kind: 'new' }); }}><Plus size={16} aria-hidden="true" />
        {orders ? 'Neuer Auftrag' : 'Neues Projekt'}</button>}>
      <form className="crm-lookup" key={String(orders)} autoComplete="off" onSubmit={event => {
        event.preventDefault();
        const data = new FormData(event.currentTarget);
        const company = field(data, 'company');
        const term = field(data, 'term');
        void run(async () => {
          await load({ orders, term, company });
          if (company) setChosen(company);
        }, 'Verzeichnis gefiltert.');
      }}>
        <label>{orders ? 'Auftragstitel oder Nummer' : 'Projektname oder Nummer'}
          <input type="search" name="term" defaultValue={filters.term} maxLength={160} /></label>
        <label>Gesellschaft<select name="company" defaultValue={filters.company}>
          <option value="">Alle Gesellschaften</option>
          {list.companies.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
        </select></label>
        <button className="craft-action" disabled={busy}><Search size={16} aria-hidden="true" />Suchen</button>
      </form>
      {!list.items.length ? <EmptyState>{!list.companies.length ? 'Für dieses Verzeichnis benötigen Sie Zugang zu einer Gesellschaft.'
        : filters.term || filters.company ? 'Keine passenden Einträge. Prüfen Sie die Suche und die Gesellschaft.'
          : orders ? 'Noch keine Aufträge. Übernehmen Sie ein angenommenes Angebot oder erfassen Sie einen Auftrag direkt.'
            : 'Noch keine Projektakte. Das erste Projekt beginnt mit Kunde, Gesellschaft und Projektnummer.'}</EmptyState> :
        <RecordTable entries={list.items} caption={orders ? 'Aufträge' : 'Projekte'} rowKey={r => r.id} columns={[
          { label: orders ? 'Auftrag' : 'Projekt', size: 'wide', render: row => <div className="org-unit">
            {!orders || row.canInspect ? <button className="record-link" disabled={busy} onClick={() => open(row)}>{row.name}</button>
              : <strong>{row.name}</strong>}
            <small>{row.number} · {when(row.createdAt)}</small>
          </div> },
          { label: 'Kunde', render: row => <div className="org-unit">{row.customer}
            <small>{list.companies.find(c => c.id === row.companyId)?.name}</small>
          </div> },
          { label: 'Status', render: row => <Tag tone={row.completed ? 'success' : 'neutral'}>
            {orders ? row.completed ? 'Bestätigt' : 'Erfasst' : row.completed ? 'Abgeschlossen' : 'In Arbeit'}</Tag> },
          { label: 'Öffnen', render: row => <div className="org-actions">
            {row.fromQuote && <button className="craft-link" disabled={busy} onClick={() => void run(async () => {
              const data = await api<Conversion>(orderPath(row.customerId) + '/' + row.id + '/basis');
              setView({ kind: 'basis', data });
            }, 'Auftragsgrundlage geladen.')}>Grundlage</button>}
            {(!orders || row.canInspect) && <button className="craft-action" disabled={busy} onClick={() => open(row)}
              aria-label={(orders ? 'Bestätigung öffnen für ' : 'Akte öffnen für ') + row.number}>
              {orders ? <FileCheck2 size={16} aria-hidden="true" /> : <HardHat size={16} aria-hidden="true" />}
              {orders ? 'Bestätigung' : 'Akte'}</button>}
            {orders && row.canReadContract && <button className="craft-action" disabled={busy}
              onClick={() => contract(row)} aria-label={'Vertrag öffnen für ' + row.number}>
              <FileText size={16} aria-hidden="true" />Vertrag</button>}
            {orders && !row.canInspect && !row.canReadContract && <span>Nur Übersicht</span>}
          </div> }
        ]} />}
      {list.next && <div><button className="craft-action" disabled={busy} onClick={() => void run(() =>
        load(filters, list.next!), 'Weitere Einträge geladen.')}>Weitere Einträge</button></div>}
    </Panel>
    {(orders ? list.manageNumbers : list.manageProjectNumbers) && list.companies.length > 0 && <Panel titleId="series-settings" icon={Hash}
      title={orders ? 'Nummernkreise' : 'Projektnummern'} caption="Format und laufenden Zähler je Gesellschaft festlegen">
      <div className="org-actions">
        <label>Gesellschaft für den Nummernkreis<select value={chosen} onChange={event => setChosen(event.target.value)}>
          <option value="">Bitte auswählen</option>
          {list.companies.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
        </select></label>
        <button className="craft-action" disabled={busy || !admin} onClick={() => admin && configure(admin)}>Nummernkreis öffnen</button>
      </div>
    </Panel>}
  </div>;
}
