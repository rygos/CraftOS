import { useLayoutEffect, useRef, useState } from 'react';
import { ArrowLeft, ArrowUpRight, Plus, RefreshCw, Search, Truck } from 'lucide-react';
import type { CatalogControls } from './catalog';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { field } from './sales';
import { SupplierEditor } from './SupplierEditor';
import { SupplierProfile } from './SupplierProfile';
import { profilePath, suppliersPath, type Editor, type Master, type Profile, type Scope,
  type SupplierIndex, type SupplierSummary } from './suppliers';
import './suppliers.css';

type Open = { master: Master; profile?: Profile; scope: Scope };
type View = { kind: 'list' } | { kind: 'new' } | { kind: 'profile'; data: Open; editor?: Editor }
  | { kind: 'saved'; id: string; scope: Scope };

export function SuppliersPanel({ index, ...controls }: CatalogControls & { index: SupplierIndex }) {
  const { api, busy, clear } = controls;
  const trigger = useRef<HTMLElement | null>(null);
  const run: CatalogControls['run'] = (action, success, invalid) => {
    if (busy) return Promise.resolve();
    trigger.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    return controls.run(action, success, invalid);
  };
  useLayoutEffect(() => {
    if (busy) return;
    if (trigger.current?.isConnected && document.activeElement === document.body) {
      trigger.current.focus({ preventScroll: true });
    }
    trigger.current = null;
  }, [busy]);
  const [list, setList] = useState(index);
  const [term, setTerm] = useState('');
  const [query, setQuery] = useState('');
  const [view, setView] = useState<View>({ kind: 'list' });

  function search(query: string, after?: string) {
    const params = new URLSearchParams({ term: query });
    if (after) params.set('after', after);
    void run(async () => {
      const result = await api<SupplierIndex>(suppliersPath + '?' + params);
      setList(after ? { ...result, items: [...list.items, ...result.items] } : result);
      setTerm(query);
      setQuery(query);
      setView({ kind: 'list' });
    }, 'Lieferanten geladen.');
  }

  async function load(id: string, scope?: Scope) {
    const fresh = await api<SupplierIndex>(suppliersPath + '?term=' + encodeURIComponent(term));
    const company = scope?.company ?? (fresh.companies.length === 1 ? fresh.companies[0].id : '');
    const on = scope?.on ?? fresh.today;
    const profile = company ? await api<Profile>(profilePath(company, id) + '?on=' + on) : undefined;
    const master = profile ?? await api<Master>(suppliersPath + '/' + id);
    setList(fresh);
    setView({ kind: 'profile', data: { master, profile, scope: { company, on } } });
  }

  function open(id: string, scope?: Scope) {
    void run(() => load(id, scope), 'Lieferantenprofil geladen.');
  }

  function save(path: string, body: object, success: string, invalid: string) {
    void run(async () => {
      const id = view.kind === 'profile'
        ? await api<unknown>(path, 'POST', body).then(() => view.data.master.id)
        : (await api<SupplierSummary>(path, 'POST', body)).id;
      const scope = view.kind === 'profile' ? view.data.scope
        : { company: list.companies.length === 1 ? list.companies[0].id : '', on: list.today };
      setView({ kind: 'saved', id, scope });
      await load(id, scope);
    }, success, invalid);
  }

  const back = <ActionButton disabled={busy} onClick={() => search(term)}>
    <ArrowLeft size={16} aria-hidden="true" />Zum Verzeichnis</ActionButton>;

  switch (view.kind) {
    case 'saved':
      return <Panel titleId="supplier-saved" title="Änderung gespeichert" focusOnOpen actions={back}>
        <p>{busy ? 'Das aktualisierte Profil wird abgerufen.' : 'Die Änderung ist bestätigt. Bitte laden Sie das Profil erneut.'}</p>
        <ActionButton disabled={busy} onClick={() => open(view.id, view.scope)}>Profil erneut laden</ActionButton>
      </Panel>;
    case 'new':
      return <SupplierEditor editor={{ kind: 'details' }} busy={busy} today={list.today}
        cancel={() => { clear(); setView({ kind: 'list' }); }} save={save} />;
    case 'profile': {
      const { data } = view;
      function edit(editor?: Editor) {
        clear();
        setView({ kind: 'profile', data, editor });
      }
      if (view.editor) return <SupplierEditor editor={view.editor} busy={busy} {...data} today={list.today}
        companyName={list.companies.find(c => c.id === data.scope.company)?.name}
        cancel={() => edit()} save={save} />;
      return <SupplierProfile key={data.master.id + data.scope.company + data.scope.on} {...data} {...controls} run={run}
        index={list} back={back} open={scope => open(data.master.id, scope)} edit={edit} />;
    }
    case 'list':
      return <Panel titleId="supplier-index" icon={Truck} title="Lieferantenverzeichnis" focusOnOpen
        actions={list.rights.edit && <button className="craft-action primary" disabled={busy}
          onClick={() => { clear(); setView({ kind: 'new' }); }}><Plus size={16} aria-hidden="true" />Lieferant anlegen</button>}>
        <form className="crm-lookup" onSubmit={event => {
          event.preventDefault();
          if (!busy) search(field(new FormData(event.currentTarget), 'term'));
        }}>
          <label>Lieferant, Nummer oder Ort<input name="term" type="search" value={query} onChange={event => setQuery(event.currentTarget.value)}
            list="supplier-suggestions" autoComplete="off" maxLength={140} readOnly={busy} /></label>
          <datalist id="supplier-suggestions">{list.items.map(row =>
            <option key={row.id} value={row.number}>{row.name} · {row.city}</option>)}</datalist>
          <button className="craft-action" aria-disabled={busy}><Search size={16} aria-hidden="true" />Suchen</button>
          <ActionButton disabled={busy} onClick={() => search('')}><RefreshCw size={16} aria-hidden="true" />Alle anzeigen</ActionButton>
        </form>
        {list.items.length === 0 ? <EmptyState icon={Truck}>{term
          ? 'Kein Treffer für „' + term + '“. Prüfen Sie die Schreibweise oder zeigen Sie alle Lieferanten an.'
          : 'Für diesen Mandanten sind noch keine Lieferanten erfasst.'}</EmptyState>
          : <RecordTable caption="Lieferanten" entries={list.items} rowKey={row => row.id} columns={[
            { label: 'Lieferant', size: 'wide', render: row => <button className="record-link" aria-disabled={busy}
              onClick={busy ? undefined : () => open(row.id)}>{row.name}<ArrowUpRight size={16} aria-hidden="true" /></button> },
            { label: 'Nummer', render: row => row.number },
            { label: 'Ort', render: row => row.city },
            { label: 'Status', render: row => <Tag tone={row.active ? 'success' : 'warning'}>{row.active ? 'Aktiv' : 'Gesperrt'}</Tag> }
          ]} />}
        {list.next && <ActionButton disabled={busy}
          onClick={() => search(term, list.next ?? undefined)}>Weitere Lieferanten laden</ActionButton>}
      </Panel>;
  }
}
