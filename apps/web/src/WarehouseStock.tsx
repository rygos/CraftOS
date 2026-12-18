import { ArrowUpRight, Boxes, Check, CirclePlus, MapPin, ShieldCheck, Warehouse } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { RefillList } from './RefillList';
import { RecordTable } from './RecordTable';
import { decimalText } from './stock';
import { branchName, labelOf, placeName, safetyState, warehouseTypes,
  type Place, type StoredArticle, type WarehouseView } from './warehouses';

type Props = {
  busy: boolean; manage: boolean; view: WarehouseView; placeId: string; select: (id: string) => void;
  addPlace: () => void; addArticle?: () => void; permit: (place: Place) => void;
  open: (item: StoredArticle) => void; refill: (item: StoredArticle) => void; more: () => void;
};

export function WarehouseStock({ view, busy, manage, placeId, select, addPlace, addArticle, permit, open, refill, more }: Props) {
  const { warehouse, places } = view;
  const place = places.find(p => p.id === placeId);
  const items = view.items.filter(item => !place || item.quantities.some(q => q.placeId === place.id));
  const where = (id: string) => {
    const bin = places.find(p => p.id === id);
    return bin ? bin.location + ' / ' + bin.code : 'Unbekannter Platz';
  };
  const quantity = (item: StoredArticle) => item.quantities.filter(q => !place || q.placeId === place.id);
  const display = (amount: string, item: StoredArticle) => decimalText(amount) + ' ' + item.stock.unit;
  return <>
    <Panel titleId="storage-site" title={warehouse.name} icon={Warehouse} focusOnOpen
      caption={[warehouse.code, warehouseTypes[warehouse.kind], branchName(warehouse.branch), warehouse.assignment].filter(Boolean).join(' · ')}
      actions={addArticle ? <button className="craft-action primary" aria-disabled={busy} onClick={busy ? undefined : addArticle}>
        <CirclePlus size={16} aria-hidden="true" />Lagerartikel einrichten</button>
        : !warehouse.writable && <Tag>Nur lesen</Tag>}>
      <dl className="stock-totals" aria-label="Gesamtes Lager">
        <div><dt>Lagerorte</dt><dd>{warehouse.locations}</dd></div>
        <div><dt>Lagerplätze</dt><dd>{places.length}</dd></div>
        <div><dt>Artikelpositionen</dt><dd>{warehouse.accounts}</dd></div>
        <div><dt>Plätze für Gefahrstoffe</dt><dd>{places.filter(p => p.permit?.allowed).length}</dd></div>
      </dl>
    </Panel>
    {(warehouse.kind === 'vehicle' || warehouse.kind === 'site') &&
      <RefillList view={view} busy={busy} refill={refill} />}
    <div className="storage-columns">
      <Panel titleId="storage-places" title="Lagerplätze" icon={MapPin} caption="Nach Platz filtern">
        <div className="storage-choices" role="group" aria-label="Lagerplatz auswählen">
          <button type="button" className="storage-choice" aria-pressed={!place} aria-disabled={busy}
            onClick={busy ? undefined : () => select('')}>
            Alle Plätze{!place && <Check size={18} aria-hidden="true" />}
          </button>
          {places.map(p => <button key={p.id} type="button" className="storage-choice" aria-pressed={p.id === placeId}
            aria-disabled={busy} onClick={busy ? undefined : () => select(p.id)}>
            <span className="stock-item">{placeName(p)}<small>{p.locationName}{p.initial && ' · Erstplatz'}</small></span>
            <span className="storage-marks">
              {p.permit?.allowed && <ShieldCheck size={18} aria-label="Gefahrstoffe freigegeben" />}
              {p.id === placeId && <Check size={18} aria-hidden="true" />}
            </span>
          </button>)}
        </div>
        {place && <div className="storage-permission">
          <Tag tone={place.permit?.allowed ? 'success' : 'neutral'}>{place.permit?.allowed
            ? 'Gefahrstoffe freigegeben' : 'Für Gefahrstoffe gesperrt'}</Tag>
          <ActionButton disabled={busy} onClick={() => permit(place)}>Platzfreigabe</ActionButton>
        </div>}
        {manage && <ActionButton disabled={busy} onClick={addPlace}>
          <CirclePlus size={16} aria-hidden="true" />Platz anlegen</ActionButton>}
      </Panel>
      <Panel titleId="storage-stock" title={place ? placeName(place) : 'Bestände'} icon={Boxes}
        caption={place ? place.locationName + ' · Bestand am gewählten Platz' : 'Eigenbestand und Konsignation getrennt'}>
        <p className="crm-muted" role="status">{items.length} Artikel im Filter · {view.items.length} von {warehouse.accounts} geladen</p>
        {items.length > 0 ? <RecordTable entries={items} rowKey={item => item.stock.id} caption="Bestand nach Eigentum" columns={[
          { label: 'Artikel', size: 'wide', render: item =>
            <button type="button" className="record-link" aria-disabled={busy} onClick={busy ? undefined : () => open(item)}>
              <span className="stock-item">{item.stock.article.name}<small>{labelOf(item.stock)}</small></span>
              <ArrowUpRight size={16} aria-hidden="true" />
            </button> },
          { label: 'Eigenbestand', numeric: true, render: item => <span className="stock-item">
            <strong>{display(place ? quantity(item)[0].own : item.stock.onHand, item)}</strong>
            {!place && quantity(item).filter(q => q.own !== '0').map(q => <small key={q.placeId}>{where(q.placeId)}
              {quantity(item).length > 1 && ' · ' + display(q.own, item)}</small>)}</span> },
          { label: 'Konsignation', numeric: true, render: item => {
            const rows = quantity(item).flatMap(q => q.consignments.map(v => ({ ...v, placeId: q.placeId })));
            return rows.length ? rows.map(v => <span key={v.placeId + (v.supplierId ?? '')} className="stock-item">
              {display(v.quantity, item)}<small>{[v.number ?? 'Fremdbestand', !place && where(v.placeId)].filter(Boolean).join(' · ')}</small>
            </span>) : '–';
          } },
          { label: 'Kennzeichnung', render: item => item.hazard
            ? <span className="stock-item"><Tag tone={item.hazard.approved ? 'warning' : 'danger'}>Gefahrstoff</Tag>
              <small>{item.hazard.number} · {item.hazard.information ? safetyState(item.hazard) : 'Angaben fehlen'}</small></span>
            : '–' }
        ]} /> : <EmptyState>{place ? 'Auf diesem Platz sind keine der geladenen Positionen gebucht.'
          : 'Für dieses Lager wurden noch keine Artikel eingerichtet.'}</EmptyState>}
        {view.next && <ActionButton disabled={busy} onClick={more}>Weitere Artikel laden</ActionButton>}
      </Panel>
    </div>
  </>;
}
