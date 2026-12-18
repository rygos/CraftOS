import { useState } from 'react';
import { ArrowLeftRight, ClipboardList, Undo2 } from 'lucide-react';
import { ActionButton, Panel } from './design';
import { destinations, markings, movementTitle, selectedSite, trackingName, type JournalLine } from './material';
import { PlacePicker } from './MovementFields';
import { decimal } from './prices';
import { field } from './sales';
import { decimalText, stockPath } from './stock';
import { labelOf, type StockCard, type WarehouseAction } from './warehouses';

type Controls = {
  busy: boolean; card: StockCard; company: string; save: WarehouseAction; done: () => Promise<void>; back: () => void;
};

export function TrackingForm({ busy, company, card, save, done, back }: Controls) {
  const prior = card.journal.tracking;
  const stock = card.item.stock;
  const initial = prior?.serial ? prior.batch ? 'both' : 'serial' : prior?.batch ? 'batch' : 'none';
  const [mode, change] = useState(initial);
  const locked = busy || mode === initial;
  return <Panel titleId="material-tracking" title="Kennzeichen festlegen" icon={ClipboardList}
    caption={stock.article.name + ' · ' + labelOf(stock)} focusOnOpen>
    <p>Die Auswahl gilt für diese Variante in allen Lagern der Gesellschaft. Ab der ersten Buchung bleibt sie fest.</p>
    <p className="crm-muted">Bisher · {trackingName(prior)}{prior ? ' · ' + prior.reason : ''}</p>
    <form className="stock-form" onSubmit={event => event.preventDefault()}>
      <div className="stock-fields">
        <label>Kennzeichenpflicht<select value={mode} disabled={busy} onChange={event => change(event.currentTarget.value)}>
          <option value="none">Ohne Kennzeichenpflicht</option>
          <option value="serial">Seriennummer</option><option value="batch">Charge</option>
          <option value="both">Seriennummer und Charge</option>
        </select></label>
        <label>Begründung<input name="reason" maxLength={300} required readOnly={busy} /></label>
      </div>
      {(mode === 'serial' || mode === 'both') && <p>Pro Seriennummer wird genau eine Einheit gebucht.</p>}
      <div className="org-actions">
        <button type="button" className="craft-action primary" aria-disabled={locked} onClick={locked ? undefined : event => {
          const form = event.currentTarget.form;
          if (!form?.reportValidity()) return;
          save(stockPath(company) + '/' + stock.id + '/tracking', { revision: prior?.revision ?? 0,
            serial: mode === 'both' || mode === 'serial', batch: mode === 'both' || mode === 'batch',
            reason: field(new FormData(form), 'reason') }, 'Kennzeichen festgelegt.', 'Prüfen Sie die Begründung.', done,
          'Die Variante wurde bereits gebucht oder die Vorgabe hat sich geändert. Laden Sie den Artikel erneut.');
        }}>Kennzeichen speichern</button>
        <ActionButton disabled={busy} onClick={back}>Abbrechen</ActionButton>
      </div>
    </form>
  </Panel>;
}

type Change = Controls & { row: JournalLine; rest: boolean };

export function CorrectionForm({ busy, card, company, row, rest, back, save, done }: Change) {
  const [requestId] = useState(() => crypto.randomUUID());
  const { entry, order } = row;
  const place = entry.address;
  const stock = card.item.stock;
  const source = card.journal.destinations.find(site => site.accountId === row.accountId);
  const options = destinations(card.journal.destinations, card.item.hazard);
  const locked = busy || !place || !source || rest && !options.length;
  const title = rest ? 'Restmaterial zurücknehmen' : 'Buchung berichtigen';
  function post(form: HTMLFormElement) {
    if (locked || !place || !source || !form.reportValidity()) return;
    const data = new FormData(form);
    const target = rest ? selectedSite(options, field(data, 'destination')) : undefined;
    if (rest && !target) return;
    save(stockPath(company) + '/' + row.accountId + '/movements', {
      requestId, sequence: source.sequence, placeId: place.placeId, kind: rest ? 'rest' : 'reverse',
      quantity: rest ? decimal(field(data, 'quantity')) : entry.quantity, reason: field(data, 'reason'),
      unit: row.unit, target, against: entry.sequence, serial: entry.serial, batch: entry.batch,
      order: order ? { customerId: order.customerId, orderId: order.orderId } : null
    }, rest ? 'Restmaterial zurückgebucht.' : 'Gegenbuchung gespeichert.',
    'Prüfen Sie Menge, Einheit, Lagerplatz und Herkunft.', done,
    'Ausgabe, Restmenge oder Freigabe haben sich geändert. Laden Sie den Artikel erneut.');
  }
  return <Panel titleId="material-correction" title={title} icon={rest ? ArrowLeftRight : Undo2}
    caption={stock.article.name + ' · ' + labelOf(stock)} focusOnOpen>
    <div className="stock-offer">
      <strong>{movementTitle(entry)} · {row.warehouse} / {entry.sequence} · {decimalText(entry.quantity)} {row.unit}</strong>
      {order && <p>Auftrag {order.number}</p>}
      {place && <p>Lagerplatz {place.location} / {place.code}{markings(entry) && ' · ' + markings(entry)}</p>}
      <p>{entry.reason}</p>
    </div>
    <form className="stock-form" onSubmit={event => event.preventDefault()}>
      {rest && row.returnable ? <>
        <p>Davon können Sie noch <strong>{decimalText(row.returnable)} {row.unit}</strong> einlagern.
          Die ursprünglichen Einstandspreise werden übernommen.</p>
        <PlacePicker busy={busy} options={options} />
        <label>Menge in {row.unit}<input name="quantity" required inputMode="decimal" pattern="[0-9]{1,9}([,.][0-9]{1,6})?"
          defaultValue={entry.serial ? '1' : ''} readOnly={busy || !!entry.serial} /></label>
      </> : <p>Die Gegenbuchung {entry.kind === 'in' ? 'verringert' : 'erhöht'} den Eigenbestand am selben Platz
        um {decimalText(entry.quantity)} {row.unit}. Die ursprüngliche Buchung bleibt sichtbar.</p>}
      <label>Begründung<input required name="reason" maxLength={300} readOnly={busy} /></label>
      <div className="org-actions">
        <button className="craft-action primary" type="button" aria-disabled={locked}
          onClick={locked ? undefined : event => { if (event.currentTarget.form) post(event.currentTarget.form); }}>
          {rest ? 'Rest zurückbuchen' : 'Gegenbuchung bestätigen'}</button>
        <ActionButton disabled={busy} onClick={back}>Abbrechen</ActionButton>
      </div>
    </form>
  </Panel>;
}
