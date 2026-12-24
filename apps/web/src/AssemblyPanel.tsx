import { Boxes, Calculator, History as HistoryIcon, ListTree } from 'lucide-react';
import { useEffect, useRef, useState, type FormEvent } from 'react';
import { RecordTable } from './RecordTable';
import { EmptyState, Panel } from './design';
import { extended, values, type CatalogControls } from './catalog';
import { decimal, display } from './prices';
import { AssemblyEditor } from './AssemblyEditor';
import { assemblySeriesPath, validAssemblySeries, type AssemblySeriesView } from './AssemblySeriesSettings';
import { assemblyPath, kinds, materialName, partName, title, type Assembly, type AssemblyKind,
  type AssemblyPage, type Details, type History, type Totals } from './assemblies';

function Calculation({ result }: { result: Totals }) {
  return <Panel icon={Calculator} titleId="assembly-totals" title={'Bedarf für ' + display(result.quantity) + ' ' + result.root.unit}>
    <p>{title(result.root)}</p>
    {result.materials.length > 0 && <>
      <h3>Material in Basiseinheiten</h3>
      <dl className="crm-facts">{result.materials.map(m => <div key={m.variant.id}>
        <dt>{materialName(m.variant)}</dt><dd>{display(m.quantity)} {m.unit}</dd>
      </div>)}</dl>
    </>}
    {result.services.length > 0 && <>
      <h3>Montagezeiten</h3>
      <dl className="crm-facts">{result.services.map(s => <div key={s.service.editionId}>
        <dt>{title(s.service)}</dt><dd>{display(s.quantity)} {s.service.unit} · {display(s.minutes)} Min.</dd>
      </div>)}</dl>
    </>}
    <strong>Gesamt · {display(result.totalMinutes)} Personenminuten</strong>
  </Panel>;
}

export function AssemblyPanel(props: CatalogControls & { first: AssemblyPage; leave: () => void }) {
  const { busy, run, api, clear, leave } = props;
  const [page, setPage] = useState(props.first);
  const [filter, setFilter] = useState('');
  const [view, setView] = useState<Details>();
  const [past, setPast] = useState(false);
  const [history, setHistory] = useState<History>();
  const [result, setResult] = useState<Totals>();
  const [editor, setEditor] = useState<AssemblyKind>();
  const [series, setSeries] = useState<AssemblySeriesView>();
  const [seriesLoading, setSeriesLoading] = useState(false);
  const editorGeneration = useRef(0);
  useEffect(() => () => { editorGeneration.current++; }, []);
  const heading = useRef<HTMLDivElement>(null);
  const item = view?.item;

  useEffect(() => {
    const title = heading.current?.querySelector('h2');
    if (title) { title.tabIndex = -1; title.focus(); }
  }, [item?.editionId, editor, series]);

  function select(next?: Details, historical = false) {
    editorGeneration.current++;
    setView(next); setPast(historical); setEditor(undefined); setSeries(undefined); setSeriesLoading(false); setHistory(undefined); setResult(undefined);
  }
  function search(number: string, more = false) {
    const query = new URLSearchParams();
    if (number) query.set('number', number);
    if (more && page.next) query.set('after', page.next);
    void run(async () => {
      const next = await api<AssemblyPage>(assemblyPath + '?' + query);
      setPage(more ? { ...next, ...extended(page, next) } : next);
      setFilter(number);
      select();
    }, 'Übersicht geladen.');
  }
  function show(row: Assembly, historical = false) {
    const url = assemblyPath + '/' + row.id + (historical ? '?editionId=' + row.editionId : '');
    void run(async () => select(await api<Details>(url), historical), 'Fassung geladen.');
  }
  function versions(row: Assembly, cursor?: number) {
    const path = assemblyPath + '/' + row.id + '/versions' + (cursor ? '?beforeRevision=' + cursor : '');
    void run(async () => {
      const next = await api<History>(path);
      setHistory(cursor && history ? { ...next, items: [...history.items, ...next.items] } : next);
    }, 'Fassungen geladen.');
  }
  function calculate(event: FormEvent<HTMLFormElement>) {
    const quantity = decimal(values(event)('quantity'));
    if (!item) return;
    setResult(undefined);
    void run(async () => setResult(await api<Totals>(assemblyPath + '/' + item.id + '/resolve', 'POST',
      { editionId: item.editionId, quantity })), 'Bedarf berechnet.', 'Prüfen Sie die Menge und die Genauigkeit der Positionen.');
  }
  function edit(kind: AssemblyKind) {
    if (busy) return;
    clear(); setEditor(kind);
    const generation = ++editorGeneration.current;
    setSeries(undefined);
    if (view) return; // Revising never consults or assigns a new number.
    setSeriesLoading(true);
    void run(async () => {
      try {
        const row = await api<AssemblySeriesView>(assemblySeriesPath);
        if (generation !== editorGeneration.current) return;
        if (!validAssemblySeries(row)) throw Error('Ungültiger Nummernkreisstand.');
        setSeries(row);
      } catch (reason) {
        if (generation === editorGeneration.current || reason === 401 || reason === 403) throw reason;
      } finally {
        if (generation === editorGeneration.current) setSeriesLoading(false);
      }
    }, '');
  }

  return <div ref={heading} className="crm-stack">
    {editor ? (view || series ? <AssemblyEditor {...props} kind={editor} view={view} numberSeries={series}
      close={() => { clear(); editorGeneration.current++; setEditor(undefined); setSeries(undefined); setSeriesLoading(false); }} saved={next => select(next)} /> :
      <Panel icon={Boxes} titleId="assembly-editor-loading" title={kinds[editor] + ' anlegen'}>
        {seriesLoading ? <p role="status">Baugruppennummernmodus wird geladen …</p> :
          <p>Der Nummernmodus konnte nicht geladen werden. Ohne aktuellen Stand ist keine Anlage möglich.</p>}
        <div className="org-actions">
          {!seriesLoading && <button type="button" className="craft-action" disabled={busy} onClick={() => edit(editor)}>Erneut versuchen</button>}
          <button type="button" className="craft-link" onClick={() => { clear(); select(); }}>Abbrechen</button>
        </div>
      </Panel>) : item && view ? <>
      <div className="org-actions">
        <button className="craft-link" disabled={busy} onClick={() => search(filter)}>Zur Übersicht</button>
        {past ? <button className="craft-link" disabled={busy} onClick={() => show(item)}>Aktuelle Fassung</button>
          : (item.kind === 'service' ? page.editLabor : page.edit) &&
            <button className="craft-action" disabled={busy} onClick={() => edit(item.kind)}>Neue Fassung</button>}
      </div>
      <div className="work-pair">
        <Panel icon={Boxes} titleId="assembly-detail" title={title(item)}>
          <p>{kinds[item.kind]} · je {item.unit} · {new Date(view.occurredAt).toLocaleString('de-DE')}</p>
          <p>Änderungsgrund · {view.reason}</p>
          {view.appliesTo && <p>Bezugsvariante · {materialName(view.appliesTo)}</p>}
          {view.minutesPerUnit !== null && <>
            <strong>Durchschnitt · {display(view.minutesPerUnit)} Minuten je {item.unit}</strong>
            <ol>{view.samples.map((s, i) => <li key={i}>
              {display(s.quantity)} {item.unit} · {display(s.minutes)} Personenminuten
            </li>)}</ol>
          </>}
          {view.parts.length > 0 && <ol>{view.parts.map((p, i) => <li key={i} className="assembly-row">
            {p.child ? <button className="craft-link" disabled={busy} onClick={() => show(p.child!, true)}>
              {partName(p)}
            </button> : <span>{partName(p)}</span>}
            <span>{display(p.quantity)} {p.pack ?? p.child?.unit}</span>
          </li>)}</ol>}
          <form className="crm-lookup" key={item.editionId} onSubmit={calculate}>
            <label>Bedarfsmenge in {item.unit}<input name="quantity" inputMode="decimal" defaultValue="1"
              maxLength={20} required onChange={() => setResult(undefined)} /></label>
            <button className="craft-action primary" disabled={busy}>Mengen berechnen</button>
          </form>
        </Panel>
        {result && <Calculation result={result} />}
      </div>
      {!history ? <button className="craft-action" disabled={busy} onClick={() => versions(item)}>Alle Fassungen</button> :
        <Panel icon={HistoryIcon} titleId="assembly-history" title="Fassungen">
          <ul>{history.items.map((row, i) => <li key={row.editionId}>
            <button className="craft-link" disabled={busy} onClick={() => show(row, true)}>{title(row)}{i === 0 ? ' · aktuell' : ''}</button>
          </li>)}</ul>
          {history.beforeRevision && <button className="craft-action" disabled={busy}
            onClick={() => versions(item, history.beforeRevision!)}>Ältere Fassungen</button>}
        </Panel>}
    </> : <Panel icon={ListTree} titleId="assembly-list" title="Stücklisten und Leistungen">
      <button className="craft-link" disabled={busy} onClick={leave}>Zur Artikelliste</button>
      <form className="crm-lookup" onSubmit={e => search(values(e)('number').trim())}>
        <label>Stammnummer<input name="number" maxLength={48} defaultValue={filter} /></label>
        <button className="craft-action" disabled={busy}>Stamm suchen</button>
      </form>
      <div className="org-actions">
        {page.editLabor && <button className="craft-action" disabled={busy} onClick={() => edit('service')}>Leistung anlegen</button>}
        {page.edit && <>
          <button className="craft-action" disabled={busy} onClick={() => edit('kit')}>Stückliste anlegen</button>
          <button className="craft-action" disabled={busy} onClick={() => edit('package')}>Leistungspaket anlegen</button>
        </>}
      </div>
      {page.items.length ? <RecordTable caption="Stücklisten und Leistungen" entries={page.items} rowKey={row => row.id}
        columns={[
          { label: 'Bezeichnung und Fassung', render: row => <button type="button" className="record-link"
            disabled={busy} onClick={() => show(row)}><Boxes size={17} aria-hidden="true" />{title(row)}</button> },
          { label: 'Art', render: row => kinds[row.kind] },
          { label: 'Einheit', size: 'short', render: row => row.unit },
        ]} /> : <EmptyState>Keine passenden Einträge vorhanden.</EmptyState>}
      {page.next && <button className="craft-action" disabled={busy} onClick={() => search(filter, true)}>Weitere Einträge</button>}
    </Panel>}
  </div>;
}
