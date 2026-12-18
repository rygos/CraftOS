import { useState } from 'react';
import { ClipboardCheck } from 'lucide-react';
import { ActionButton, Panel } from './design';
import { labelCaption, markings, orderRef } from './material';
import { OrderPicker } from './MovementFields';
import { decimal } from './prices';
import type { ProjectIndex } from './projects';
import { address, remaining, type HeldStock, type PickAction } from './reservations';
import { field } from './sales';
import { decimalText, type StockControls } from './stock';
import type { Place, StockCard, WarehouseAction } from './warehouses';

type Controls = Pick<StockControls, 'api' | 'busy' | 'clear' | 'run'>;
type Props = {
  card: StockCard; path: string; places: Place[]; save: WarehouseAction;
  done: (row: HeldStock) => Promise<void>; cancel: () => void;
};
const invalid = 'Prüfen Sie Auftrag, Platz, Menge und Begründung.';
const conflict = 'Die Menge oder der Stand hat sich geändert. Brechen Sie ab und aktualisieren Sie die Reservierung.';
const actions = {
  pick: ['Kommissionieren', 'Kommissionierung speichern', 'Die Menge bleibt im Lager und wird für die Ausgabe bereitgestellt.'],
  'put-back': ['Zurücklegen', 'Zurücklegen bestätigen', 'Die Menge bleibt für diesen Auftrag reserviert.'],
  issue: ['Material ausgeben', 'Ausgabe buchen', 'Diese Buchung verringert Eigenbestand und Reservierung um dieselbe Menge.'],
  release: ['Reservierung freigeben', 'Freigabe bestätigen', 'Die Menge wird für andere Aufträge verfügbar und bleibt im Lager.']
};

function QuantityFields({ busy, unit, serial, title, submit, cancel }: {
  busy: boolean; unit: string; serial: boolean; title: string; submit: (data: FormData) => void; cancel: () => void;
}) {
  return <>
    <div className="stock-fields">
      <label>Menge in {unit}<input name="quantity" required inputMode="decimal" pattern="[0-9]{1,9}([,.][0-9]{1,6})?"
        defaultValue={serial ? '1' : ''} readOnly={busy || serial} /></label>
      <label>Begründung<input name="reason" required maxLength={300} pattern=".*\S.*" readOnly={busy} /></label>
    </div>
    <div className="org-actions">
      <button type="button" className="craft-action primary" aria-disabled={busy} onClick={event => {
        const form = event.currentTarget.form;
        if (!busy && form?.reportValidity()) submit(new FormData(form));
      }}>{title}</button>
      <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
    </div>
  </>;
}

export function NewReservation({ card, path, places, save, done, cancel, orders, initialPlace, company, ...controls }:
  Props & Controls & { orders: ProjectIndex; initialPlace: string; company: string }) {
  const { busy } = controls;
  const { stock } = card.item;
  const [requestId] = useState(() => crypto.randomUUID());
  const labels = card.journal.labels.filter(row => !row.supplierId && row.free !== '0');
  const matches = labels.filter(row => row.placeId === initialPlace);
  const preferred = matches.length === 1 ? matches[0] : labels.length === 1 ? labels[0] : undefined;
  const [position, setPosition] = useState(preferred ? String(labels.indexOf(preferred)) : '');
  const selected = position ? labels[Number(position)] : undefined;

  function submit(data: FormData) {
    if (!selected) return;
    save<HeldStock>(path, { requestId, order: orderRef(field(data, 'order')), placeId: selected.placeId,
      serial: selected.serial, batch: selected.batch, quantity: decimal(field(data, 'quantity')), reason: field(data, 'reason') },
    'Material reserviert.', invalid, done, 'Der ausgewählte Bestand reicht nicht mehr aus. Aktualisieren Sie die Reservierungen.');
  }

  return <Panel titleId="reservation-new" title="Material reservieren" icon={ClipboardCheck}
    caption={stock.article.name + ' · ' + stock.warehouse} focusOnOpen>
    <form className="stock-form" onSubmit={event => event.preventDefault()}>
      <OrderPicker {...controls} company={company} initial={orders} />
      <label>Platz und Bestand<select required value={position} disabled={busy} onChange={event => {
        controls.clear(); setPosition(event.currentTarget.value);
      }}>
        <option value="">Bestand wählen…</option>
        {labels.map((row, i) => <option key={i} value={i}>
          {address(places, row.placeId)} · {labelCaption(row, stock.unit)}
        </option>)}
      </select></label>
      {selected && <p className="storage-note">{address(places, selected.placeId)} · {labelCaption(selected, stock.unit)}</p>}
      <QuantityFields busy={busy} serial={!!card.journal.tracking?.serial} unit={stock.unit} title="Reservieren"
        submit={submit} cancel={cancel} />
    </form>
  </Panel>;
}

export function PickForm({ card, path, places, save, done, cancel, busy, row, action }:
  Props & { busy: boolean; row: HeldStock; action: PickAction }) {
  const { stock } = card.item;
  const [requestId] = useState(() => crypto.randomUUID());
  const [title, button, description] = actions[action];
  const limit = action === 'issue' || action === 'put-back' ? row.picked : remaining(row);

  function submit(data: FormData) {
    save<HeldStock>(path + '/' + row.id + '/' + action, {
      requestId, order: { orderId: row.order.orderId, customerId: row.order.customerId },
      revision: row.revision, sequence: action === 'issue' ? stock.sequence : undefined,
      placeId: action === 'release' ? undefined : row.placeId,
      quantity: decimal(field(data, 'quantity')), reason: field(data, 'reason')
    }, title + ' · gespeichert.', invalid, done, conflict);
  }

  return <Panel titleId="reservation-action" title={title} icon={ClipboardCheck}
    caption={stock.article.name + ' · Auftrag ' + row.order.number} focusOnOpen>
    <form className="stock-form" onSubmit={event => event.preventDefault()}>
      <div className="stock-offer">
        <strong>{stock.warehouse} · {address(places, row.placeId)}</strong>
        {markings(row) && <span>{markings(row)}</span>}
        <div className="stock-figure">Höchstens<strong>{decimalText(limit)} {stock.unit}</strong></div>
        <p>{description}</p>
      </div>
      <QuantityFields busy={busy} unit={stock.unit} serial={!!row.serial} title={button} submit={submit} cancel={cancel} />
    </form>
  </Panel>;
}
