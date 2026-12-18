import { ArrowLeft, ArrowLeftRight, Boxes, ClipboardList, History, PackagePlus, RefreshCw, SlidersHorizontal } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { amount, articleName, decimalText, states, type Statement, type StockAccess, type Warehouse } from './stock';
import { markings, movementTitle } from './material';
import { isReceipt } from './warehouses';
import { evidenceTime } from './suppliers';

type Props = Warehouse & {
  access: StockAccess; data: Statement; back: () => void; refresh: () => void; post: () => void;
  showWarehouse: (warehouse: string) => void; policy: () => void; prepare: () => void; earlier: (before: number) => void;
};

export function StockDetail({ busy, name, access, data, back, refresh, post, policy, prepare, earlier, showWarehouse }: Props) {
  const { row, history } = data;
  const { stock } = row;
  const [label, tone, explanation] = states[row.status];
  const before = history.earlier;
  const warehouse = history.warehouseId;
  const show = (quantity: string) => amount(quantity, stock);
  return <div className="workspace-stack stock-workspace">
    <div className="record-tools">
      <ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Zur Bestandsliste</ActionButton>
      <ActionButton disabled={busy} onClick={refresh}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
    </div>
    <div className="stock-pair">
      <Panel titleId="stock-item" title={stock.name} icon={Boxes} caption={name + ' · ' + articleName(stock)} focusOnOpen>
        <div className="record-tools">
          <div className="stock-figure">Verfügbar<strong>{show(stock.available)}</strong></div>
          {row.belowMinimum && <Tag tone="danger">Unter Mindestbestand</Tag>}
        </div>
        <p className="crm-muted">Gebucht {show(stock.onHand)} · reserviert {show(stock.reserved)}</p>
        <dl className="stock-totals" aria-label="Bestandsgrenzen">
          <div><dt>Mindestbestand</dt><dd>{show(stock.minimum)}</dd></div>
          <div><dt>Meldebestand</dt><dd>{show(stock.reorder)}</dd></div>
          <div><dt>Zielbestand</dt><dd>{show(stock.target)}</dd></div>
        </dl>
        {(!warehouse && !history.writable) && <p>Ordnen Sie das Kürzel unter „Lager“ einer Niederlassung zu.</p>}
        {(warehouse || (history.writable && (access.post || access.levels))) && <div className="org-actions">
          {warehouse && <ActionButton disabled={busy} onClick={() => showWarehouse(warehouse)}>
            <Boxes size={16} aria-hidden="true" />Lagerplätze öffnen</ActionButton>}
          {access.post && history.writable && !warehouse && <ActionButton disabled={busy} onClick={post}>
            <ArrowLeftRight size={16} aria-hidden="true" />Bestand buchen</ActionButton>}
          {history.writable && access.levels && <ActionButton disabled={busy} onClick={policy}>
            <SlidersHorizontal size={16} aria-hidden="true" />Schwellen ändern</ActionButton>}
        </div>}
      </Panel>
      <Panel titleId="stock-advice" title="Bestellvorschlag" icon={PackagePlus} actions={<Tag tone={tone}>{label}</Tag>}>
        <dl className="stock-calculation">
          <div><dt>Verfügbar</dt><dd>{show(stock.available)}</dd></div>
          <div><dt>Im Zulauf</dt><dd>+ {show(row.incoming)}</dd></div>
          <div><dt>Vorgemerkt</dt><dd>+ {show(row.pending)}</dd></div>
          <div><dt>Planbestand</dt><dd>{show(row.projected)}</dd></div>
        </dl>
        <p>{explanation}</p>
        {row.status === 'needed' && <div className="stock-offer">
          <div className="stock-figure">Vorschlag<strong>{show(row.suggested)}</strong></div>
          <p>Ziel {show(stock.target)} − Planbestand {show(row.projected)}</p>
          {access.prepare ? <button className="craft-action primary" aria-disabled={busy} onClick={busy ? undefined : prepare}>
            <PackagePlus size={16} aria-hidden="true" />Bedarf vorbereiten</button>
            : <p>Der Einkauf kann den Vorschlag als offenen Bedarf übernehmen.</p>}
        </div>}
        <p className="crm-muted">Versandte und bestätigte Bestellungen zählen zum Zulauf. Offene Bedarfe, Entwürfe,
          Freigaben und Sendungen ohne sichere Zustellung bleiben vorgemerkt.</p>
      </Panel>
    </div>
    <div className="stock-pair">
      <Panel titleId="stock-history" title="Bestandsbewegungen" icon={History}>
        {history.movements.length ? <RecordTable entries={history.movements} rowKey={entry => entry.sequence}
          caption="Buchungen, neueste zuerst" columns={[
            { label: 'Buchung', size: 'wide', render: entry => <span className="stock-item">
              {movementTitle(entry)} · {entry.sequence}
              {markings(entry) && <small>{markings(entry)}</small>}
              {entry.address && <small>{[entry.address.location + ' / ' + entry.address.code, entry.address.supplierName]
                .filter(Boolean).join(' · ')}</small>}
              <small><time dateTime={entry.recordedAt}>{evidenceTime(entry.recordedAt)}</time></small></span> },
            { label: 'Grund', render: entry => entry.reason },
            { label: 'Menge', numeric: true, render: entry => (isReceipt(entry.kind) ? '+ ' : '− ') + show(entry.quantity) }
          ]} /> : <EmptyState>Für diesen Lagerartikel gibt es noch keine Buchungen.</EmptyState>}
        {before && <ActionButton disabled={busy} onClick={() => earlier(before)}>Ältere Buchungen laden</ActionButton>}
      </Panel>
      <Panel titleId="stock-policies" title="Schwellenverlauf" caption={'Letzte 25 Fassungen · ' + stock.unit} icon={ClipboardList}>
        <RecordTable entries={history.policies} rowKey={entry => entry.revision} caption="Änderungen an den Schwellen" columns={[
          { label: 'Fassung', size: 'wide', render: entry => <span className="stock-item">
            {entry.revision} · {entry.enabled ? 'Aktiv' : 'Pausiert'}
            <small><time dateTime={entry.recordedAt}>{evidenceTime(entry.recordedAt)}</time></small></span> },
          { label: 'Grund', render: entry => entry.reason },
          { label: 'Min. / Meldung / Ziel', numeric: true, render: entry =>
            [entry.minimum, entry.reorder, entry.target].map(decimalText).join(' / ') }
        ]} />
      </Panel>
    </div>
  </div>;
}
