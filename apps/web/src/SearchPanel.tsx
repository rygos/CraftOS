import { useEffect, useRef, useState } from 'react';
import { ContactRound, FileText, ListFilter, Search } from 'lucide-react';
import { EmptyState, Panel } from './design';
import { RecordTable } from './RecordTable';
import type { CatalogControls } from './catalog';
import { CustomersPanel } from './CustomersPanel';
import type { CustomerDetail, CustomerPage } from './customers';
import { DocumentPanel } from './DocumentPanel';
import type { DocumentEntry, DocumentPage } from './documents';

const sources = { customer: 'Stammdaten', contact: 'Kontakt', title: 'Titel oder Dateiname',
  text: 'Dateiinhalt', ocr: 'Erkannter Text' };
type Hit = { module: 'customers' | 'documents'; id: string; title: string; source: keyof typeof sources;
  excerpt: string; version: number | null };
type Results = { customers: number; documents: number; items: Hit[]; next: number | null };
type Target = { kind: 'customer'; first: CustomerPage; detail: CustomerDetail } |
  { kind: 'document'; first: DocumentPage; detail: DocumentEntry };

export function SearchPanel(props: CatalogControls & { members: string[] }) {
  const { busy, run, api, clear } = props;
  const [query, setQuery] = useState('');
  const [scope, setScope] = useState('all');
  const [offset, setOffset] = useState(0);
  const [result, setResult] = useState<Results>();
  const [target, setTarget] = useState<Target>();
  const term = useRef<HTMLInputElement>(null);
  const summary = useRef<HTMLParagraphElement>(null);

  useEffect(() => { term.current?.focus(); }, []);

  useEffect(() => {
    if (result) summary.current?.focus();
  }, [result]);

  function search(start = 0) {
    setResult(undefined);
    setTarget(undefined);
    void run(async () => {
      const match = await api<Results>('/search', 'POST', { query, scope, offset: start });
      setOffset(start);
      setResult(match);
    }, 'Suche abgeschlossen.', 'Geben Sie einen Suchbegriff mit Buchstaben oder Ziffern ein.');
  }

  function open(hit: Hit) {
    setResult(undefined);
    void run(async () => {
      if (hit.module === 'customers') {
        const first = await api<CustomerPage>('/crm/customers/search', 'POST', {});
        const detail = await api<CustomerDetail>('/crm/customers/' + hit.id);
        setTarget({ kind: 'customer', first, detail });
      } else {
        const first = await api<DocumentPage>('/documents');
        const detail = await api<DocumentEntry>('/documents/' + hit.id);
        setTarget({ kind: 'document', first, detail });
      }
    }, 'Aktueller Datensatz geöffnet.');
  }

  if (target) return <div className="crm-stack">
    <div><button className="craft-link" disabled={busy} onClick={() => search(offset)}>Zurück zur Suche</button></div>
    {target.kind === 'customer'
      ? <CustomersPanel first={target.first} selected={target.detail} busy={busy} run={run}
        preview={api} file={props.file} clear={clear} api={(path, method, data) => api('/crm' + path, method, data)} />
      : <DocumentPanel {...props} first={target.first} selected={target.detail} />}
  </div>;

  const total = result ? result.customers + result.documents : 0;
  return <div className="crm-stack">
    <Panel icon={Search} titleId="search-query" title="Kunden und Dokumente durchsuchen">
      <form className="crm-lookup" role="search" onSubmit={event => { event.preventDefault(); search(); }}>
        <label>Suchbegriff<input ref={term} type="search" placeholder="Name, Nummer oder Dokumenttext" value={query} required maxLength={120} disabled={busy}
          autoComplete="off" onChange={event => { clear(); setResult(undefined); setQuery(event.target.value); }} /></label>
        <label>Bereich<select value={scope} disabled={busy}
          onChange={event => { clear(); setResult(undefined); setScope(event.target.value); }}>
          <option value="all">Alle Bereiche</option>
          <option value="customers">Kunden</option>
          <option value="documents">Dokumente</option>
        </select></label>
        <button className="craft-action primary" disabled={busy}>Suchen</button>
      </form>
      <p className="crm-muted">Verwenden Sie ganze Wörter oder Nummern. Die Suche berücksichtigt aktive Kunden, sichtbare Kontaktnamen und die letzte freigegebene Dokumentversion mit Text oder Texterkennung.</p>
    </Panel>
    {result && <Panel icon={ListFilter} titleId="search-results" title="Suchergebnisse">
      <p ref={summary} tabIndex={-1}>{total === 0 ? 'Keine passenden Einträge gefunden.' :
        <>{total} Treffer · Kunden {result.customers} · Dokumente {result.documents}</>}</p>
      {total === 0 && <EmptyState icon={Search}>Prüfen Sie die Schreibweise oder versuchen Sie einen einzelnen Begriff.</EmptyState>}
      {result.items.length > 0 && <RecordTable entries={result.items} rowKey={hit => hit.module + hit.id}
        caption="Treffer der globalen Suche" columns={[
          { label: 'Eintrag', render: hit => <button type="button" className="record-link" disabled={busy}
            onClick={() => open(hit)}>
            {hit.module === 'customers' ? <ContactRound size={17} aria-hidden="true" /> : <FileText size={17} aria-hidden="true" />}
            {hit.title}
          </button> },
          { label: 'Fundstelle', render: hit => <div className="org-unit">
            {hit.module === 'customers' ? 'Kunde' : 'Dokument · Version ' + hit.version}
            <small>{sources[hit.source]}</small>
          </div> },
          { label: 'Auszug', size: 'wide', render: hit => <p dir="auto">{hit.excerpt}</p> },
        ]} />}
      {(offset > 0 || result.next !== null) && <div className="org-actions">
        {offset > 0 && <button className="craft-action" disabled={busy}
          onClick={() => search(Math.max(0, offset - 20))}>Vorherige Treffer</button>}
        {result.next !== null && <button className="craft-action" disabled={busy}
          onClick={() => search(result.next ?? 0)}>Nächste Treffer</button>}
      </div>}
    </Panel>}
  </div>;
}
