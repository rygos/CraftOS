import { ArrowLeft, ArrowUpRight, CheckCheck, CircleAlert, FileCheck2, Inbox, RefreshCw, ShoppingCart, Upload } from 'lucide-react';
import { useState } from 'react';
import { eur, type BillingControls } from './billing';
import { extended } from './catalog';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { formats, incomingFormat, issues, searchInbox, type Inbox as IncomingPage, type IncomingFile,
  type Purchases } from './electronic';
import { toBase64 } from './files';
import { IncomingDetail } from './IncomingDetail';
import { InvoiceMatch } from './InvoiceMatch';
import { comparisonState, type Comparison } from './matching';
import { RecordTable } from './RecordTable';
import { date, when } from './sales';

export type ElectronicView = { kind: 'inbox'; data: IncomingPage } | { kind: 'purchases'; data: Purchases };

function Import({ controls, open }: { controls: BillingControls; open: (file: IncomingFile) => void }) {
  const { busy, run, api, path } = controls;
  const [picked, setPicked] = useState<File>();
  const [confirmed, setConfirmed] = useState(false);
  const format = picked && incomingFormat(picked);
  return <Panel titleId="incoming-upload" focusOnOpen icon={Upload} title="E-Rechnung einlesen"
    caption="Verwenden Sie hier ausschließlich Testdateien ohne echte Daten.">
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      if (!format || !picked) return;
      if (!confirmed) return;
      void run(async () => {
        open(await api<IncomingFile>(path + '/incoming', 'POST', { format, original: await toBase64(picked), confirmed }));
      }, 'Prüfbericht erstellt.', 'Die Datei wurde vor der Archivierung abgewiesen. Prüfen Sie Dateityp, Größe und Dateiprüfung.');
    }}>
      <div className="incoming-drop">
        <label>Rechnungsdatei<input type="file" accept=".xml,.pdf" required disabled={busy}
          aria-describedby="incoming-size" onChange={event => { setPicked(event.currentTarget.files?.[0]); setConfirmed(false); }} /></label>
        <small id="incoming-size">XRechnung 3.0.2 als UBL-XML bis 512 KiB oder ZUGFeRD 2.5.2 im Profil EN 16931 als PDF bis 4 MiB.</small>
        <div role="status">{picked && (format ?
          <Tag tone="neutral">{formats[format]} · {picked.size.toLocaleString('de-DE')} Byte</Tag> :
          <strong>Bitte wählen Sie eine XML- oder PDF-Datei in der erlaubten Größe.</strong>)}</div>
      </div>
      <label className="quote-check">
        <input type="checkbox" required name="confirmed" disabled={busy || !format}
          checked={confirmed} onChange={event => setConfirmed(event.currentTarget.checked)} />
        Original und Prüfbericht in {controls.company.name} ablegen, auch bei einer fachlichen Sperre
      </label>
      <button className="craft-action primary" disabled={busy || !format}>
        <FileCheck2 size={16} aria-hidden="true" />Prüfen und archivieren</button>
    </form>
  </Panel>;
}

type InboxProps = { controls: BillingControls; page: IncomingPage; update: (next: IncomingPage) => void };
export function InvoiceInbox({ controls, page, update }: InboxProps) {
  const { path, busy, run, api, clear, index: { rights } } = controls;
  const [focus, setFocus] = useState<'upload' | IncomingFile>();
  const [term, setTerm] = useState('');
  const [status, setStatus] = useState('');
  const [reload, setReload] = useState(false);
  const route = path + '/incoming';
  const refresh = (more = false) => void run(async () => {
    const next = await api<IncomingPage>(route + (more && page.next ? '?after=' + page.next : ''));
    update(more ? extended(page, next) : next);
    setFocus(undefined); setReload(false);
  }, 'Eingangsrechnungen geladen.');
  if (focus) return <>
    <div><button className="craft-link" disabled={busy} onClick={() => {
      if (reload) refresh();
      else { clear(); setFocus(undefined); }
    }}><ArrowLeft size={16} aria-hidden="true" />Zurück zum Rechnungseingang</button></div>
    {focus === 'upload' ? <Import controls={controls} open={file => {
      setFocus(file); setReload(true); setTerm(''); setStatus('');
    }} /> : <IncomingDetail key={focus.id} initial={focus} controls={controls} changed={() => setReload(true)} />}
  </>;

  const rows = searchInbox(page.items, term, status);
  const counters = [
    { label: 'Eingänge', icon: Inbox, count: page.items.length },
    { label: 'Geprüft', icon: FileCheck2, count: page.items.filter(row => row.status === 'checked').length },
    { label: 'Gesperrt', icon: CircleAlert, count: page.items.filter(row => row.status === 'rejected').length },
    { label: 'Übergeben', icon: CheckCheck, count: page.items.filter(row => row.transferred).length },
  ];
  return <Panel titleId="incoming-list" title="Rechnungseingang" icon={Inbox} focusOnOpen
    caption="XRechnung und ZUGFeRD · Gespeicherte Eingänge mit Prüfbericht"
    actions={<>
      <button className="craft-action" disabled={busy} onClick={() => refresh()}>
        <RefreshCw size={16} aria-hidden="true" />Aktualisieren</button>
      {rights.receiveIncoming && <button className="craft-action primary" disabled={busy}
        onClick={() => { clear(); setFocus('upload'); }}><Upload size={16} aria-hidden="true" />E-Rechnung einlesen</button>}
    </>}>
    <div className="invoice-metrics">
      {counters.map(({ label, icon: Icon, count }) => <div key={label}>
        <Icon size={18} aria-hidden="true" /><span>{label}</span><strong>{count}</strong>
      </div>)}
    </div>
    {page.next && <small>Zähler und Suche beziehen sich auf die {page.items.length} geladenen Dateien.</small>}
    {page.items.length === 0 ? <EmptyState>Für diese Gesellschaft wurden noch keine Rechnungen eingelesen.</EmptyState> :
      <>
        <div className="invoice-search">
          <label>Lieferant, Nummer oder Format<input type="search" value={term} onChange={event => setTerm(event.target.value)} /></label>
          <label>Prüfstatus<select value={status} onChange={event => setStatus(event.target.value)}>
            <option value="">Alle Eingänge</option><option value="checked">Geprüft</option>
            <option value="rejected">Gesperrt</option><option value="transferred">Übergeben</option>
          </select></label>
        </div>
        {rows.length === 0 ? <EmptyState>Kein Eingang passt zur Auswahl.</EmptyState> :
          <RecordTable entries={rows} caption="Eingangsrechnungen" rowKey={row => row.id} columns={[
            { label: 'Lieferant und Beleg', size: 'wide', render: row => <div className="org-unit">
              <button className="record-link" disabled={busy} onClick={() => void run(async () =>
                setFocus(await api<IncomingFile>(route + '/' + row.id)), 'Prüfbericht geladen.')}>
                {row.seller ?? 'Prüfgrund ansehen'} <ArrowUpRight size={16} aria-hidden="true" /></button>
              <small>{row.number ?? issues[row.reason]}</small>
            </div> },
            { label: 'Eingang', render: row => <div className="org-unit">
              <span>{formats[row.format]}</span><small>{when(row.receivedAt)}</small>
            </div> },
            { label: 'Prüfung', render: row => row.status === 'checked' ?
              <Tag tone="success">Geprüft</Tag> : <Tag tone="danger">Gesperrt</Tag> },
            { label: 'Einkauf', render: row => row.transferred ? 'Übergeben' : row.status === 'checked' ? 'Offen' : '–' },
            { label: 'Zahlbetrag', numeric: true, render: row => row.payable ? eur(row.payable) : '–' },
          ]} />}
      </>}
    {page.next && <button disabled={busy} className="craft-action" onClick={() => refresh(true)}>Weitere Eingänge laden</button>}
  </Panel>;
}

export function PurchaseQueue({ controls, page, update }: { controls: BillingControls; page: Purchases;
  update: (next: Purchases) => void }) {
  const { busy, run, path, api } = controls;
  const [comparison, setComparison] = useState<Comparison>();
  const matched = new Set(page.matched);
  const show = (next: Comparison) => {
    if (next.matchedAt && !matched.has(next.incomingId)) {
      update({ ...page, matched: [...matched, next.incomingId] });
    }
    setComparison(next);
  };
  if (comparison) return <InvoiceMatch key={comparisonState(comparison) + comparison.receiptKey}
    data={comparison} controls={controls} update={show}
    back={() => { controls.clear(); setComparison(undefined); }} />;
  const refresh = (more = false) => void run(async () => {
    const next = await api<Purchases>(path + '/purchases' + (more && page.next ? '?after=' + page.next : ''));
    update(more ? { ...next, ...extended(page, next),
      matched: next.matched && [...matched, ...next.matched] } : next);
  }, 'Bestellbezüge geladen.');
  return <Panel titleId="purchase-list" icon={ShoppingCart} title="Bestellbezüge im Einkauf" focusOnOpen
    caption="Geprüfte Rechnungseingänge · Zur Zuordnung an eine Bestellung übergeben"
    actions={<ActionButton disabled={busy} onClick={() => refresh()}>
      <RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>}>
    {page.items.length === 0 ? <EmptyState>Für den Einkauf liegen noch keine Bestellbezüge vor.</EmptyState> :
      <RecordTable entries={page.items} caption="Übergebene Bestellbezüge" rowKey={row => row.id} columns={[
        { label: 'Bestellung', render: row => <div className="org-unit">
          <strong>{row.orderReference}</strong><small>{row.seller}</small>
          {page.canCompare && matched.has(row.incomingId) && <Tag tone="neutral">Abgleich erfasst</Tag>}
          {page.canCompare && <ActionButton
            aria-label={(matched.has(row.incomingId) ? 'Ansehen ' : 'Abgleichen ') + row.number} disabled={busy}
            onClick={() => void run(async () => show(await api<Comparison>(path + '/purchases/' + row.incomingId + '/match')),
              'Belege verglichen.')}>{matched.has(row.incomingId) ? 'Ansehen' : 'Abgleichen'}</ActionButton>}</div> },
        { label: 'Rechnung', render: row => <div className="org-unit">{row.number}<small>{date(row.issuedOn)}</small></div> },
        { label: 'Übergabe', render: row => <div className="org-unit">{when(row.transferredAt)}
          <details><summary>Nachweis</summary><small>Konto {row.transferredBy}</small>
            <div className="org-unit"><small>SHA-256</small><code>{row.digest}</code></div></details></div> },
        { label: 'Brutto', numeric: true, render: row => eur(row.gross) },
        { label: 'Zahlbetrag', numeric: true, render: row => eur(row.payable) },
      ]} />}
    {page.next && <ActionButton disabled={busy} onClick={() => refresh(true)}>Weitere Bestellbezüge laden</ActionButton>}
  </Panel>;
}
