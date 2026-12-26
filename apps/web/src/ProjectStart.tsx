import { useRef, useState } from 'react';
import { BadgePlus, Building2, Search } from 'lucide-react';
import { extended } from './catalog';
import { type CrmControls, type Customer, type CustomerPage } from './customers';
import { EmptyState, Panel } from './design';
import { OrderNumberEntry, orderInput, useOrderEntry } from './OrderNumberEntry';
import { ProjectNumberEntry, projectInput, useProjectEntry } from './ProjectNumberEntry';
import { orderPath, projectPath, type ProjectControls, type ProjectIndex } from './projects';
import { field } from './sales';

export function PartyLookup({ api, busy, run, choose, businesses, except }: CrmControls & {
  choose: (row: Customer) => void; businesses?: boolean; except?: string;
}) {
  const [results, setResults] = useState<CustomerPage>();
  const [query, setQuery] = useState('');
  function search(term: string, after?: string) {
    void run(async () => {
      const match = await api<CustomerPage>('/crm/customers/search', 'POST',
        { term: term || undefined, after, kind: businesses ? 'business' : undefined });
      setResults(after && results ? { ...match, ...extended(results, match) } : match);
      setQuery(term);
    }, 'Treffer geladen.');
  }
  const visible = results?.items.filter(row => row.id !== except);
  return <Panel icon={Building2} titleId="project-party" title={businesses ? 'Partner auswählen' : 'Kunde auswählen'} focusOnOpen
    caption={businesses ? 'Wählen Sie ein aktives Unternehmen aus dem Kundenstamm. Der Partner erhält keinen Zugang zur Akte.' : undefined}>
    <form className="crm-lookup" autoComplete="off" onSubmit={event => {
      event.preventDefault(); search(field(new FormData(event.currentTarget), 'term'));
    }}>
      <label>{businesses ? 'Unternehmen oder Nummer' : 'Kundenname oder Nummer'}
        <input type="search" maxLength={160} name="term" placeholder="Alle anzeigen" /></label>
      <button className="craft-action" disabled={busy}><Search size={16} aria-hidden="true" />Suchen</button>
    </form>
    {visible && (!visible.length ? <EmptyState>Keine passenden Einträge gefunden.</EmptyState> :
      <ul>{visible.map(row => <li className="tenant-row" key={row.id}>
        <button className="record-link" type="button" disabled={busy} onClick={() => choose(row)}>{row.name}</button>
        <small>{row.number}</small>
      </li>)}</ul>)}
    {results?.next && <button className="craft-action" onClick={() => search(query, results.next!)} disabled={busy}>Weitere Treffer</button>}
  </Panel>;
}

export function ProjectStart({ index, cancel, saved, company, ...controls }: ProjectControls & {
  index: ProjectIndex; company: string; cancel: () => void; saved: (row: Customer, id: string) => Promise<void>;
}) {
  const [customer, select] = useState<Customer>();
  const request = useRef('');
  const { api, busy, run } = controls;
  const order = index.listingOrders;
  const numbers = useOrderEntry(api, run);
  const projects = useProjectEntry(api, run);
  const entry = order ? numbers : projects;
  const initialCompany = company || (index.companies.length === 1 ? index.companies[0].id : '');
  return <div className="crm-stack">
    <div><button className="craft-link" disabled={busy} onClick={cancel}>Zurück zum Verzeichnis</button></div>
    {!customer ? <PartyLookup {...controls} choose={row => {
      select(row);
      entry.load(initialCompany);
    }} /> :
      <Panel icon={BadgePlus} titleId="create-project" title={order ? 'Auftrag erfassen' : 'Projekt anlegen'} focusOnOpen
        caption={customer.number + ' · ' + customer.name} actions={<button className="craft-link" disabled={busy}
          onClick={() => { request.current = ''; select(undefined); }}>Kunde wechseln</button>}>
        <form autoComplete="off" className="crm-stack" onChange={() => { request.current = ''; }} onSubmit={event => {
          event.preventDefault();
          const data = new FormData(event.currentTarget);
          const companyId = field(data, 'company');
          const name = field(data, 'name');
          if (!entry.ready || companyId !== entry.choice?.company) return;
          void run(async () => {
            request.current ||= crypto.randomUUID();
            const row = order
              ? await api<{ id: string }>(orderPath(customer.id), 'POST', orderInput(numbers.choice!, data, name, request.current))
              : await api<{ id: string }>(projectPath(customer.id), 'POST',
                projectInput(projects.choice!, name, field(data, 'number'), request.current));
            await saved(customer, row.id);
          }, order ? 'Auftrag erfasst.' : 'Projekt angelegt.');
        }}>
          <div className="crm-fields">
            <label>Gesellschaft<select required name="company" defaultValue={initialCompany} disabled={busy}
              onChange={event => entry.load(event.target.value)}>
              <option value="" disabled>Bitte auswählen</option>
              {index.companies.map(c => <option value={c.id} key={c.id}>{c.name}</option>)}
            </select></label>
            {!order && <ProjectNumberEntry entry={projects} busy={busy} />}
            {order && <OrderNumberEntry choice={numbers.choice} busy={busy} />}
            <label>{order ? 'Auftragstitel' : 'Projektname'}<input maxLength={160} required name="name" /></label>
          </div>
          {order && <p>Um Preise und Leistungen aus einem Angebot zu übernehmen, öffnen Sie dessen Annahme.</p>}
          <div className="org-actions"><button className="craft-action primary" disabled={busy || !entry.ready}>{order ? 'Auftrag speichern' : 'Projekt speichern'}</button>
            <button type="button" className="craft-action" disabled={busy} onClick={cancel}>Abbrechen</button></div>
        </form>
      </Panel>}
  </div>;
}
