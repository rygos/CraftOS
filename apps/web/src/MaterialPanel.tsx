import { useEffect, useRef, useState } from 'react';
import { ArrowLeft, History } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { combineJournal, emptyFilters, journalUrl, markings, movementTitle, trackingName, type Journal,
  type JournalFilters, type JournalLine, type PriceVersion, type Receipt, type Valuation } from './material';
import { CorrectionForm, TrackingForm } from './MovementDetails';
import { PricePanel, ValuePanel } from './MovementPrices';
import { RecordTable } from './RecordTable';
import { decimalText, stockPath, type StockControls } from './stock';
import { evidenceTime } from './suppliers';
import { isReceipt, labelOf, type StockCard, type WarehouseAction } from './warehouses';
import './material.css';

export type MaterialView = { section: 'journal' | 'tracking' } | { section: 'value'; value: Valuation };
type Props = Pick<StockControls, 'api' | 'busy' | 'clear' | 'run'> & {
  first: MaterialView; company: string; card: StockCard; post: boolean; save: WarehouseAction;
  done: () => Promise<void>; back: () => void;
};
type Detail = { mode: 'price'; versions: PriceVersion[]; receipt: Receipt } | { mode: 'correction'; row: JournalLine; rest: boolean };

export function MaterialPanel({ first, company, card, post, save, done, back, ...controls }: Props) {
  const { busy, api, clear, run } = controls;
  const { stock } = card.item;
  const base = stockPath(company) + '/' + stock.id;
  const [detail, setDetail] = useState<Detail>();
  const [value, setValue] = useState(first.section === 'value' ? first.value : undefined);
  const [journal, setJournal] = useState(card.journal);
  const [draft, setDraft] = useState(emptyFilters);
  const [applied, setApplied] = useState(emptyFilters);
  const summary = useRef<HTMLParagraphElement>(null);
  useEffect(() => {
    if (journal !== card.journal) summary.current?.focus();
  }, [journal, card.journal]);
  const { rights, tracking } = journal;
  const active = { ...card, journal };
  const cancel = () => { clear(); setDetail(undefined); };
  const props = { busy, card: active, company, save, done, back: cancel };

  function prices(receipt: Receipt) {
    const url = stockPath(company) + '/' + receipt.accountId + '/movements/' + receipt.sequence + '/prices';
    void run(async () => setDetail({ mode: 'price', receipt, versions: await api<PriceVersion[]>(url) }),
      'Einstandspreise geladen.');
  }

  function search(next: JournalFilters, before?: string) {
    if (busy) return;
    void run(async () => {
      const result = await api<Journal>(journalUrl(base, next, before));
      setJournal(before ? combineJournal(journal, result) : result);
      if (!before) { setApplied(next); setDraft(next); }
    }, 'Bewegungsjournal geladen.', 'Prüfen Sie die Suchbegriffe.');
  }

  function actions(row: JournalLine) {
    const { entry } = row;
    const writable = journal.destinations.some(site => site.accountId === row.accountId);
    const returned = !!row.returnable && row.returnable !== '0';
    const priced = rights.value && !entry.action && (entry.kind === 'in' || entry.kind === 'take');
    const trace = row.order && markings(entry) && (applied.order || !applied.serial && !applied.batch);
    if (!priced && !trace && !(post && writable && (returned || row.reversible))) return '–';
    return <div className="material-options">
      {trace && <ActionButton disabled={busy} onClick={() =>
        search({ order: '', serial: entry.serial ?? '', batch: entry.batch ?? '' })}>Herkunft anzeigen</ActionButton>}
      {priced && <ActionButton disabled={busy} onClick={() =>
        prices({ accountId: row.accountId, warehouse: row.warehouse, sequence: entry.sequence })}>Einstandspreis</ActionButton>}
      {post && writable && returned && <ActionButton disabled={busy} onClick={() => {
        clear(); setDetail({ mode: 'correction', row, rest: true });
      }}>Rest zurücknehmen</ActionButton>}
      {post && writable && row.reversible && <ActionButton disabled={busy} onClick={() => {
        clear(); setDetail({ mode: 'correction', row, rest: false });
      }}>Berichtigen</ActionButton>}
    </div>;
  }

  function filter(key: keyof JournalFilters, label: string) {
    const options = journal.items.map(row => key === 'order' ? row.order?.number : row.entry[key]);
    const id = 'material-suggestions-' + key;
    return <label>{label}<input type="search" readOnly={busy} maxLength={key === 'order' ? 80 : 64}
      value={draft[key]} list={id} onChange={event => {
        clear(); setDraft({ ...draft, [key]: event.currentTarget.value });
      }} />
      <datalist id={id}>{[...new Set(options)].map(item => item ? <option value={item} key={item} /> : null)}</datalist>
    </label>;
  }

  function content() {
    if (detail?.mode === 'price') return <PricePanel {...controls} {...props} receipt={detail.receipt}
      versions={detail.versions} done={async () => {
        if (value) setValue(await api<Valuation>(base + '/valuation?day=' + value.day));
        setDetail(undefined);
      }} />;
    if (detail?.mode === 'correction') return <CorrectionForm {...props} row={detail.row} rest={detail.rest} />;
    if (value) return <ValuePanel {...controls} company={company} card={active} back={back} value={value}
      today={first.section === 'value' ? first.value.day : value.day} select={setValue} price={prices} />;
    if (first.section === 'tracking') return <TrackingForm {...props} back={back} />;
    const filters = [applied.serial, applied.batch, applied.order].filter(Boolean).join(' · ');
    const before = journal.next;
    return <>
      <div className="record-tools">
        <ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Zum Lagerartikel</ActionButton>
        <Tag>{trackingName(tracking)}</Tag>
      </div>
      <Panel titleId="material-journal" title="Bewegungsjournal" icon={History}
        caption={stock.article.name + ' · ' + labelOf(stock) + ' · Alle zugänglichen Lager'} focusOnOpen>
        <form className="material-filter" onSubmit={event => { event.preventDefault(); search(draft); }}>
          {filter('serial', 'Seriennummer')}
          {filter('batch', 'Charge')}
          {rights.orders && filter('order', 'Auftragsnummer')}
          <button type="submit" className="craft-action primary" aria-disabled={busy}>Suchen</button>
          <ActionButton disabled={busy} onClick={() => search(emptyFilters)}>Zurücksetzen</ActionButton>
        </form>
        <p ref={summary} tabIndex={-1} className="crm-muted" role="status">
          {journal.items.length} {journal.items.length === 1 ? 'Buchung' : 'Buchungen'} geladen{filters && ' · Auswahl ' + filters}.
          Die Suche verwendet vollständige Kennzeichen{rights.orders ? ' oder Auftragsnummern' : ''}.</p>
        {journal.items.length ? <div className="material-journal">
          <RecordTable entries={journal.items} rowKey={row => row.accountId + '/' + row.entry.sequence}
            caption="Herkunft und Verwendung der Variante" columns={[
              { label: 'Bewegung', size: 'wide', render: row => <span className="stock-item">
                {movementTitle(row.entry)}<small>{evidenceTime(row.entry.recordedAt)}</small>
                <small>{row.entry.reason}</small>
              </span> },
              { label: 'Lager und Platz', render: row => <span className="stock-item">
                {row.warehouse} / {row.entry.sequence}
                {row.entry.address && <small>{row.entry.address.location} / {row.entry.address.code}</small>}
                {row.related && <small>Bezug · {row.related.warehouse} / {row.related.sequence}</small>}
              </span> },
              { label: 'Herkunft und Kennzeichen', render: row => <span className="stock-item">
                {row.order && <strong>Auftrag {row.order.number}</strong>}
                {markings(row.entry) || (!row.order && !row.origins.length ? '–' : null)}
                {row.origins.map((part, i) => <small key={i}>
                  Zugang {part.warehouse} / {part.sequence} · {decimalText(part.quantity)} {row.unit}
                </small>)}
              </span> },
              { label: 'Menge', numeric: true, render: row => <span className="stock-item">
                {(isReceipt(row.entry.kind) ? '+ ' : '− ') + decimalText(row.entry.quantity) + ' ' + row.unit}
                {row.returnable && <small>Rückgabe möglich · {decimalText(row.returnable)} {row.unit}</small>}
              </span> },
              { label: 'Aktionen', render: actions }
            ]} />
        </div> : <EmptyState>{filters ? 'Für diese Auswahl gibt es keine Buchungen.' : 'Noch keine Bewegungen für diese Variante.'}</EmptyState>}
        {before && <ActionButton disabled={busy} onClick={() => search(applied, before)}>Ältere Bewegungen laden</ActionButton>}
      </Panel>
    </>;
  }
  return <div className="workspace-stack stock-workspace">{content()}</div>;
}
