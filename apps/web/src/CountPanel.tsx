import { useLayoutEffect, useRef, useState } from 'react';
import { ArrowLeft, ArrowUpRight, ClipboardList, RefreshCw, ScanBarcode } from 'lucide-react';
import { CountDetail } from './CountDetail';
import { CountForm, type CountTask } from './CountForm';
import { CountScan } from './CountScan';
import { countStatus, difference, moreCounts, previousCounts, type CountFile, type CountPage } from './counts';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { markings } from './material';
import { RecordTable } from './RecordTable';
import { address } from './reservations';
import { decimalText, type StockControls } from './stock';
import { evidenceTime } from './suppliers';
import type { WarehouseAction, WarehouseView } from './warehouses';
import './counts.css';

type Props = Pick<StockControls, 'api' | 'busy' | 'run' | 'clear'> & {
  first: CountPage; initialPlace: string; path: string; view: WarehouseView;
  save: WarehouseAction; back: () => void; journal: (account: string) => void;
};

export function CountPanel({ first, initialPlace, path, view, save, back, journal, ...controls }: Props) {
  const { api, busy, clear, run } = controls;
  const { warehouse, places } = view;
  const [list, setList] = useState(first);
  const [closed, setClosed] = useState(false);
  const [scan, setScan] = useState(false);
  const [file, setFile] = useState<CountFile>();
  const [task, setTask] = useState<CountTask>();
  const marker = useRef<HTMLParagraphElement>(null);
  const focusList = useRef(false);
  useLayoutEffect(() => {
    if (focusList.current) marker.current?.focus();
    focusList.current = false;
  }, [list]);
  const title = warehouse.code + ' · ' + warehouse.name;
  const place = (id: string) => warehouse.code + ' · ' + address(places, id);

  function load(completed: boolean, after?: string) {
    void run(async () => {
      const result = await api<CountPage>(path + '?closed=' + completed + (after ? '&after=' + after : ''));
      focusList.current = !file && (closed !== completed || !!after);
      setList(after ? moreCounts(list, result) : result);
      setClosed(completed);
      setFile(undefined);
    }, 'Inventur geladen.');
  }

  function detail(id: string) {
    void run(async () => setFile(await api<CountFile>(path + '/' + id)), 'Zählung geladen.');
  }

  function earlier(current: CountFile) {
    void run(async () => {
      const older = await api<CountFile>(path + '/' + current.row.id + '?before=' + current.earlier);
      setFile(previousCounts(current, older));
    }, 'Ältere Schritte geladen.');
  }

  function content() {
    if (task) return <CountForm task={task} path={path} busy={busy} save={save}
      caption={place(task.action === 'count' ? task.label.placeId : task.file.row.placeId)}
      done={async result => { setFile(result); setScan(false); setTask(undefined); }}
      cancel={() => { clear(); setTask(undefined); }} />;
    if (scan) return <CountScan {...controls} places={places} path={path} caption={title} initialPlace={initialPlace}
      found={(reading, label) => setTask({ action: 'count', scan: reading, label })}
      cancel={() => { clear(); setScan(false); }} />;
    if (file) return <CountDetail file={file} caption={place(file.row.placeId)} busy={busy}
      back={() => load(file.row.closed)} refresh={() => detail(file.row.id)} earlier={() => earlier(file)}
      choose={action => { clear(); setTask({ action, file }); }} journal={() => journal(file.row.accountId)} />;
    return <>
      <div className="record-tools">
        <ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Zum Lager</ActionButton>
        <ActionButton disabled={busy} onClick={() => load(closed)}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
      </div>
      <Panel titleId="count-index" title="Inventur" caption={title} icon={ClipboardList} focusOnOpen
        actions={list.record && <button className="craft-action primary" type="button" aria-disabled={busy}
          onClick={busy ? undefined : () => { clear(); setScan(true); }}>
          <ScanBarcode size={17} aria-hidden="true" />Artikel zählen</button>}>
        {!list.record && <p className="crm-muted">{list.approve
          ? 'Sie können offene Differenzen prüfen und buchen.' : 'Sie haben Lesezugriff auf die Inventur.'}</p>}
        <div className="record-tools">
          <div className="org-actions section-nav" role="group" aria-label="Stand der Inventur">
            <ActionButton aria-pressed={!closed} disabled={busy} onClick={() => load(false)}>Offene Differenzen</ActionButton>
            <ActionButton aria-pressed={closed} disabled={busy} onClick={() => load(true)}>Abgeschlossen</ActionButton>
          </div>
          <p className="crm-muted" role="status" tabIndex={-1} ref={marker}>
            {list.items.length} {list.items.length === 1 ? 'Zählung' : 'Zählungen'} geladen</p>
        </div>
        {list.items.length ? <RecordTable entries={list.items} rowKey={row => row.id} caption="Inventur je Lagerplatz" columns={[
          { label: 'Artikel', size: 'wide', render: row => <button className="record-link" type="button"
            aria-disabled={busy} onClick={busy ? undefined : () => detail(row.id)}>
            <span className="stock-item"><strong>{row.article.name}</strong>
              <small>{row.article.number} · {row.article.variant} · {row.id.slice(-8).toUpperCase()}</small></span>
            <ArrowUpRight size={16} aria-hidden="true" /></button> },
          { label: 'Lagerplatz', render: row => <span className="stock-item">{address(places, row.placeId)}
            {markings(row) && <small>{markings(row)}</small>}</span> },
          { label: 'Soll', numeric: true, render: row => decimalText(row.latest.expected) + ' ' + row.unit },
          { label: 'Gezählt', numeric: true, render: row => decimalText(row.latest.counted) + ' ' + row.unit },
          { label: 'Differenz', numeric: true, render: row => <strong>{difference(row.latest.difference)} {row.unit}</strong> },
          { label: 'Stand', render: row => <span className="stock-item"><Tag
            tone={!row.closed ? 'warning' : row.latest.action === 'reject' ? 'neutral' : 'success'}>{countStatus(row)}</Tag>
            <small>{evidenceTime(row.latest.recordedAt)}</small></span> }
        ]} /> : <EmptyState>{closed ? 'Noch keine abgeschlossenen Zählungen.' : 'Keine offenen Differenzen in diesem Lager.'}</EmptyState>}
        {list.next && <ActionButton disabled={busy} onClick={() => load(closed, list.next ?? undefined)}>
          Weitere Zählungen laden</ActionButton>}
      </Panel>
    </>;
  }
  return <div className="workspace-stack stock-workspace inventory-counts">{content()}</div>;
}
