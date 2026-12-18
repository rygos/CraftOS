import { useState } from 'react';
import { ArrowLeftRight } from 'lucide-react';
import { ActionButton, Panel } from './design';
import { destinations, labelCaption, orderRef, selectedSite, usable } from './material';
import { OrderPicker, PlacePicker, TagFields } from './MovementFields';
import { decimal } from './prices';
import { field } from './sales';
import { decimalText, type Source, type StockControls } from './stock';
import { eligiblePlaces, isReceipt, labelOf, movementNames, placeName, safetyState, suppliersAt,
  type MovementKind, type Place, type StockCard, type WarehouseAction } from './warehouses';

type Booking = Pick<StockControls, 'api' | 'busy' | 'clear' | 'run'> & {
  path: string; company: string; save: WarehouseAction; cancel: () => void; done: () => Promise<void>;
  card: StockCard; places: Place[]; options: Source[]; initialPlace: string; consign: boolean;
};
const actions = { ...movementNames, move: 'Umlagern' };

export function MovementForm({ path, company, save, card, places, options, initialPlace, consign, done, cancel,
  ...controls }: Booking) {
  const { busy, clear } = controls;
  const { item, journal } = card;
  const { stock, hazard } = item;
  const [requestId] = useState(() => crypto.randomUUID());
  const [kind, setKind] = useState<MovementKind | 'move'>('in');
  const [target, setTarget] = useState(initialPlace);
  const [vendor, setVendor] = useState('');
  const ordinary = kind === 'move' ? 'out' : kind;
  const allowed = eligiblePlaces(item, places, ordinary);
  const placeId = allowed.some(p => p.id === target) ? target : allowed.length === 1 ? allowed[0].id : '';
  const position = item.quantities.find(q => q.placeId === placeId);
  const needsVendor = ordinary !== 'in' && ordinary !== 'out';
  const suppliers = kind === 'consign' ? [...new Map(options.map(s => [s.id, s])).values()] : suppliersAt(item, placeId);
  const supplier = suppliers.some(s => s.id === vendor) ? vendor : suppliers.length === 1 ? suppliers[0].id : '';
  const sites = destinations(journal.destinations, hazard, placeId);
  const rule = journal.tracking;
  const tracked = rule?.serial || rule?.batch;
  const receipt = kind === 'in' || kind === 'consign';
  const labels = usable(journal.labels, placeId, needsVendor ? supplier : null);
  const depleted = !receipt && placeId && (!needsVendor || supplier) && !labels.length;
  const blocked = !allowed.length || (needsVendor && !!placeId && !suppliers.length) || !!depleted;
  const reason = hazard && isReceipt(ordinary) && !hazard.approved ? 'Eine freigegebene Sicherheitsinformation fehlt.'
    : !allowed.length ? ordinary === 'out' ? 'Kein Eigenbestand an diesem Lager.'
      : kind === 'return' || kind === 'take' ? 'Keine verfügbare Konsignation auf einem zulässigen Platz.'
        : 'Kein Platz ist für Gefahrstoffe freigegeben.'
      : depleted ? 'Für diesen Platz ist keine freie Menge verfügbar.' : 'Kein aktiver Lieferant ist dem Artikel zugeordnet.';
  const title = kind === 'take' ? 'Eigentum übernehmen' : kind === 'return' ? 'Rückgabe bestätigen'
    : kind === 'move' ? 'Umlagerung bestätigen' : 'Buchung bestätigen';
  const locked = busy || blocked || kind === 'move' && !sites.length;

  function post(form: HTMLFormElement) {
    if (locked || !form.reportValidity()) return;
    const data = new FormData(form);
    const chosen = labels.find((_, index) => String(index) === field(data, 'label'));
    const destination = selectedSite(sites, field(data, 'destination'));
    if (kind === 'move' && !destination) return;
    const serial = receipt ? field(data, 'serial') || null : chosen?.serial;
    const batch = receipt ? field(data, 'batch') || null : chosen?.batch;
    save(path, { requestId, sequence: stock.sequence, kind, placeId, supplierId: needsVendor ? supplier : null,
      unit: stock.unit, serial, batch, target: kind === 'move' ? destination : undefined,
      order: kind === 'out' ? orderRef(field(data, 'order')) : undefined,
      quantity: decimal(field(data, 'quantity')), reason: field(data, 'reason') },
    kind === 'move' ? 'Bestand umgelagert.' : 'Bestand gebucht.',
    'Prüfen Sie Menge, Kennzeichen, Lagerplatz und Zuordnung.', done,
    tracked ? 'Kennzeichen, Menge oder Freigabe passen nicht. Prüfen Sie Bestand und bisherige Zugänge.'
      : 'Menge, Eigentum oder Freigabe passen nicht zum aktuellen Stand. Bitte prüfen Sie den Lagerartikel.');
  }

  return <div className="stock-workspace">
    <Panel titleId="storage-post" title="Bestand buchen" icon={ArrowLeftRight} focusOnOpen
      caption={[stock.warehouse, stock.article.name, labelOf(stock)].join(' · ')}>
      <form className="stock-form" onSubmit={event => event.preventDefault()}>
        <div className="stock-fields">
          <label>Buchungsart<select value={kind} disabled={busy} onChange={event => {
            const next = event.currentTarget.value;
            if (next in actions) { clear(); setKind(next as keyof typeof actions); setTarget(placeId); setVendor(''); }
          }}>
            {Object.entries(actions).filter(([key]) => consign || key === 'in' || key === 'out' || key === 'move')
              .map(([key, title]) => <option value={key} key={key}>{title}</option>)}
          </select></label>
          <label>Lagerplatz<select required value={placeId} disabled={busy || !allowed.length}
            onChange={event => { clear(); setTarget(event.currentTarget.value); setVendor(''); }}>
            <option value="">Platz wählen…</option>
            {allowed.map(p => <option value={p.id} key={p.id}>{placeName(p)}</option>)}
          </select></label>
        </div>
        {placeId && <div className="stock-offer">
          <strong>Eigenbestand am Platz · {decimalText(position?.own ?? '0')} {stock.unit}</strong>
          {position?.consignments.map(v => <p key={v.supplierId ?? placeId}>{v.name ?? 'Konsignation'} · {decimalText(v.quantity)} {stock.unit}</p>)}
          {hazard && <p>{hazard.number} · {safetyState(hazard)}</p>}
          {ordinary === 'out' && !tracked && !!labels.length && labels[0].free !== position?.own &&
            <p>Frei verfügbar · {decimalText(labels[0].free)} {stock.unit}</p>}
        </div>}
        {needsVendor && !blocked && <label>Lieferant<select name="supplier" required disabled={busy || !placeId}
          value={supplier} onChange={event => { clear(); setVendor(event.currentTarget.value); }}>
          <option value="">{placeId ? 'Lieferant wählen…' : 'Zuerst den Lagerplatz wählen'}</option>
          {suppliers.map(s => <option value={s.id} key={s.id}>{s.number} · {s.name}</option>)}
        </select></label>}
        {blocked && <p className="storage-note" role="status">{reason}</p>}
        {kind === 'take' && !blocked && <p>Die Menge wechselt am selben Platz vom Lieferanten in Ihren Eigenbestand.</p>}
        {kind === 'return' && !blocked && <p>Die Rückgabe verringert nur den Bestand des Lieferanten an diesem Platz.</p>}
        {tracked && rule && receipt && <TagFields {...controls} rule={rule} variant={stock.article.variantId} />}
        {tracked && !receipt && !blocked && <label>Verfügbares Kennzeichen<select name="label" required
          key={placeId + supplier + kind} defaultValue={labels.length === 1 ? '0' : ''} disabled={busy || !labels.length}>
          <option value="">{labels.length ? 'Kennzeichen wählen…' : 'Platz und Bestand wählen'}</option>
          {labels.map((row, i) => <option key={i} value={i}>{labelCaption(row, stock.unit)}</option>)}
        </select></label>}
        {kind === 'move' && !blocked && <PlacePicker key={placeId} busy={busy} options={sites} />}
        {kind === 'out' && !blocked && journal.rights.orders && <OrderPicker {...controls} company={company} />}
        <div className="stock-fields">
          <label>Menge in {stock.unit}<input name="quantity" required inputMode="decimal" pattern="[0-9]{1,9}([,.][0-9]{1,6})?"
            defaultValue={rule?.serial ? '1' : ''} readOnly={busy || rule?.serial} /></label>
          <label>Buchungsgrund<input name="reason" maxLength={300} required readOnly={busy} /></label>
        </div>
        <div className="org-actions">
          <button type="button" className="craft-action primary" aria-disabled={locked}
            onClick={locked ? undefined : event => { if (event.currentTarget.form) post(event.currentTarget.form); }}>
            {title}</button>
          <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
        </div>
      </form>
    </Panel>
  </div>;
}
