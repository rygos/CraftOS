import { useState } from 'react';
import { ArrowUpRight, Boxes, CirclePlus, Landmark, RefreshCw, Search } from 'lucide-react';
import { products, type Products } from './catalog';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { amount, appendPage, articleName, sources, states, stockPath, unchanged, type Proposal, type Source,
  type Statement, type StockAccess, type StockControls, type StockHistory, type StockPage } from './stock';
import { warehousePath, type WarehouseIndex } from './warehouses';
import { StockDetail } from './StockDetail';
import { NewStock, StockEditor } from './StockEditors';
import './stock.css';

type Props = StockControls & { access: StockAccess; first?: StockPage; showWarehouse: (company: string, warehouse: string) => void };
type View = { kind: 'list' } | { kind: 'add'; catalog: Products; locations?: string[] } | { kind: 'saved'; id: string }
  | { kind: 'detail'; data: Statement } | { kind: 'post' | 'policy'; data: Statement }
  | { kind: 'prepare'; data: Statement; options: Source[] };

export function StockPanel({ access, first, showWarehouse, ...controls }: Props) {
  const { busy, api, clear, run } = controls;
  const [company, setCompany] = useState(first ? access.companies[0].id : '');
  const [page, setPage] = useState(first);
  const [view, setView] = useState<View>({ kind: 'list' });
  const [filter, setFilter] = useState('');
  const [query, setQuery] = useState('');
  const [codes, setCodes] = useState<string[]>(() => warehouses(first));
  const name = access.companies.find(c => c.id === company)?.name ?? '';
  const scoped = { ...controls, company, name };
  const path = stockPath(company);

  async function load(id: string, input?: string, after?: string) {
    const code = (input ?? filter).trim().toUpperCase();
    const params = new URLSearchParams();
    if (code) params.set('warehouse', code);
    if (after) params.set('after', after);
    const result = await api<StockPage>(stockPath(id) + (params.size ? '?' + params : ''));
    setPage(after && page ? appendPage(page, result) : result);
    setCodes([...new Set([...(id === company ? codes : []), ...warehouses(result)])]);
    setCompany(id);
    setFilter(code);
    if (input !== undefined) setQuery(code);
    setView({ kind: 'list' });
  }

  function reload(code?: string) {
    void run(() => load(company, code), 'Bestände geladen.', 'Bitte ein gültiges Lagerkürzel eingeben.');
  }

  async function read(id: string) {
    const url = path + '/' + id;
    const [row, history] = await Promise.all([api<Proposal>(url + '/proposal'), api<StockHistory>(url)]);
    if (!unchanged(row.stock, history)) throw 409;
    setView({ kind: 'detail', data: { row, history } });
  }

  function open(id: string) {
    void run(() => read(id), 'Lagerartikel geladen.');
  }

  async function saved(id: string, warehouse?: string) {
    if (warehouse && filter && filter !== warehouse) {
      setQuery('');
      setFilter('');
    }
    setView({ kind: 'saved', id });
    await read(id);
  }

  function local(next: View) {
    clear();
    setView(next);
  }

  if (view.kind === 'saved') return <Panel titleId="stock-saved" title="Änderung gespeichert" focusOnOpen>
    <p>{busy ? 'Der neue Bestand wird geladen.' : 'Die Änderung ist bestätigt. Rufen Sie den aktuellen Stand erneut ab.'}</p>
    <ActionButton disabled={busy} onClick={() => open(view.id)}>Lagerartikel öffnen</ActionButton>
  </Panel>;

  if (view.kind === 'add') return <NewStock {...scoped} catalog={view.catalog} filter={filter} codes={codes} locations={view.locations}
    cancel={() => local({ kind: 'list' })} saved={saved} />;

  if (view.kind === 'detail') {
    const data = view.data;
    const stock = data.row.stock;
    return <StockDetail {...scoped} data={data} access={access} back={() => reload()} refresh={() => open(stock.id)}
      showWarehouse={id => showWarehouse(company, id)}
      post={() => local({ kind: 'post', data })} policy={() => local({ kind: 'policy', data })}
      prepare={() => void run(async () => {
        setView({ kind: 'prepare', data, options: await sources(api, stock) });
      }, 'Bezugsquellen geladen.')}
      earlier={before => void run(async () => {
        const more = await api<StockHistory>(path + '/' + stock.id + '?before=' + before);
        if (!unchanged(stock, more)) throw 409;
        setView({ kind: 'detail', data: { ...data, history: { ...more, movements: [...data.history.movements, ...more.movements] } } });
      }, 'Weitere Buchungen geladen.')} />;
  }

  if (view.kind !== 'list') return <StockEditor {...scoped} kind={view.kind} row={view.data.row}
    options={view.kind === 'prepare' ? view.options : []}
    cancel={() => local({ kind: 'detail', data: view.data })} saved={saved} />;

  const picker = access.companies.length < 2 ? null : <label>Gesellschaft
    <select value={company} aria-disabled={busy} onChange={event => {
      const id = event.currentTarget.value;
      if (!busy && id) void run(() => load(id, ''), 'Bestände geladen.');
    }}>
      {!company && <option value="">Gesellschaft wählen…</option>}
      {access.companies.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
    </select></label>;

  if (!page) return <Panel titleId="stock-select" title="Lager öffnen" icon={Landmark} focusOnOpen>
    {picker ?? <EmptyState>Für die Bedarfsermittlung benötigen Sie die Zuordnung zu einer Gesellschaft.</EmptyState>}
  </Panel>;

  const rows = page.items;
  const after = page.next;
  const needed = rows.filter(r => r.status === 'needed').length;
  const short = rows.filter(r => r.belowMinimum).length;
  function add() {
    void run(async () => {
      const [catalog, index] = await Promise.all([
        api<Products>(products + '/search', 'POST', {}), api<WarehouseIndex>(warehousePath(company))]);
      setView({ kind: 'add', catalog, locations: index.structured
        ? index.warehouses.filter(w => w.writable).map(w => w.code) : undefined });
    }, 'Artikelstamm geladen.');
  }

  return <div className="workspace-stack stock-workspace">
    <Panel titleId="stock-board" title="Bestände und Nachschub" icon={Boxes} focusOnOpen
      caption={[name, filter ? 'Lager ' + filter : 'Alle Lager'].join(' · ')}
      actions={<><ActionButton disabled={busy} onClick={() => reload()}>
        <RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
        {access.levels && <button className="craft-action primary" aria-disabled={busy} onClick={busy ? undefined : add}>
          <CirclePlus size={17} aria-hidden="true" />Lagerartikel einrichten</button>}</>}>
      <form className="stock-filter" onSubmit={event => { event.preventDefault(); if (!busy) reload(query); }}>
        {picker}
        <label>Lagerkürzel<input value={query} readOnly={busy} onChange={event => { clear(); setQuery(event.currentTarget.value); }}
          autoComplete="off" list="stock-codes" maxLength={48} placeholder="Alle Lager" /></label>
        <datalist id="stock-codes">{codes.map(code => <option key={code}>{code}</option>)}</datalist>
        <button className="craft-action" aria-disabled={busy}><Search size={16} aria-hidden="true" />Filtern</button>
        {(filter || query) && <ActionButton disabled={busy} onClick={() => reload('')}>Zurücksetzen</ActionButton>}
      </form>
      {rows.length ? <>
        <dl className="stock-totals" aria-label="Geladene Positionen">
          <div><dt>Positionen geladen</dt><dd>{rows.length}</dd></div>
          <div><dt>Unter Mindestbestand</dt><dd>{short}</dd></div>
          <div><dt>Bestellvorschläge</dt><dd>{needed}</dd></div>
        </dl>
        <div className="stock-list"><RecordTable entries={rows} rowKey={r => r.stock.id} caption="Bedarf nach Lagerartikel" columns={[
          { label: 'Artikel und Lager', render: ({ stock }) => <button className="record-link" aria-disabled={busy}
            onClick={busy ? undefined : () => open(stock.id)}>
            <span className="stock-item">{stock.name}<small>{articleName(stock)}</small></span><ArrowUpRight size={16} aria-hidden="true" />
          </button> },
          { label: 'Verfügbar', numeric: true, render: row => <span className="stock-item">
            <strong>{amount(row.stock.available, row.stock)}</strong>
            <progress aria-hidden="true" max={Number(row.stock.target)} value={Math.min(Number(row.stock.available), Number(row.stock.target))}
              className={row.belowMinimum ? 'low' : undefined} />
            {row.belowMinimum && <small className="stock-low">Unter Minimum</small>}
          </span> },
          { label: 'Meldebestand', numeric: true, render: r => amount(r.stock.reorder, r.stock) },
          { label: 'Im Zulauf', numeric: true, render: r => amount(r.incoming, r.stock) },
          { label: 'Vorgemerkt', numeric: true, render: r => amount(r.pending, r.stock) },
          { label: 'Vorschlag', numeric: true, render: r => r.status === 'needed' ? <strong>{amount(r.suggested, r.stock)}</strong> : '–' },
          { label: 'Status', render: r => <Tag tone={states[r.status][1]}>{states[r.status][0]}</Tag> }
        ]} /></div>
        {after && <ActionButton disabled={busy} onClick={() => void run(() => load(company, undefined, after),
          'Weitere Positionen geladen.')}>Weitere Positionen laden</ActionButton>}
      </> : <EmptyState icon={Boxes}>{filter ? 'Für dieses Lager wurden keine Artikel gefunden.'
        : access.levels ? 'Richten Sie einen Lagerartikel ein, um den ersten Bestand zu buchen.'
          : 'Für diese Gesellschaft gibt es noch keine Lagerartikel.'}</EmptyState>}
    </Panel>
  </div>;
}

function warehouses(page?: StockPage) {
  return [...new Set(page?.items.map(r => r.stock.warehouse))];
}
