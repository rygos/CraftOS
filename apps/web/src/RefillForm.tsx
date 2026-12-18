import { useRef, useState } from 'react';
import { ArrowRightLeft } from 'lucide-react';
import { ActionButton, Panel } from './design';
import { labelCaption } from './material';
import { decimal } from './prices';
import { allowedRefill, type RefillPlan } from './refills';
import { field } from './sales';
import { decimalText } from './stock';
import { labelOf, placeName, type WarehouseAction } from './warehouses';

type Props = {
  busy: boolean; path: string; plan: RefillPlan; name: string; initialPlace: string; save: WarehouseAction;
  done: () => Promise<void>; clear: () => void; cancel: () => void;
};

export function RefillForm({ busy, path, plan, name, initialPlace, save, done, clear, cancel }: Props) {
  const { stock, source, options, targets, serial, missing } = plan;
  const [picked, setPicked] = useState(0);
  const [requestId] = useState(() => crypto.randomUUID());
  const [invalid, setInvalid] = useState(false);
  const amount = useRef<HTMLInputElement>(null);
  const reason = useRef<HTMLInputElement>(null);
  const { row, maximum } = options[picked];
  const display = (value: string) => decimalText(value) + ' ' + stock.unit;
  const [targetId, setTargetId] = useState(initialPlace);
  const target = targets.find(place => place.id === targetId) ?? (targets.length === 1 ? targets[0] : undefined);

  function confirm(form: HTMLFormElement) {
    if (busy || !form.reportValidity()) return;
    const data = new FormData(form);
    const quantity = decimal(field(data, 'quantity'));
    if (!allowedRefill(quantity, maximum)) {
      setInvalid(true);
      amount.current?.focus();
      return;
    }
    const placeId = field(data, 'target');
    if (!targets.some(place => place.id === placeId)) return;
    save(path, {
      requestId, kind: 'move', unit: stock.unit, sequence: source.sequence, placeId: row.placeId,
      serial: row.serial, batch: row.batch, quantity, reason: field(data, 'reason'),
      target: { accountId: stock.id, placeId, sequence: stock.sequence,
        refill: { source: source.revision, target: stock.limits.revision } }
    }, display(quantity) + ' von ' + source.warehouse + ' nach ' + stock.warehouse + ' umgelagert.',
    'Prüfen Sie Menge, Plätze und Buchungsgrund.', done,
    'Bestand, Bedarf oder Freigaben haben sich geändert. Brechen Sie ab und aktualisieren Sie das Lager.');
  }

  return <div className="stock-workspace">
    <Panel titleId="refill-form" title={stock.article.name + ' nachfüllen'} icon={ArrowRightLeft}
      caption={labelOf(stock)} focusOnOpen>
      <dl className="stock-totals" aria-label="Bedarf am Ziel">
        <div><dt>Zielbestand</dt><dd>{display(stock.limits.target)}</dd></div>
        <div><dt>Verfügbar</dt><dd>{display(stock.available)}</dd></div>
        <div><dt>Fehlmenge</dt><dd>{display(missing)}</dd></div>
        <div><dt>Vorschlag</dt><dd>{display(source.quantity)}</dd></div>
      </dl>
      <form className="stock-form" onSubmit={event => event.preventDefault()}>
        <div className="stock-fields">
          <div className="stock-item"><strong>Von {source.name} · {source.warehouse}</strong>
            <small>{display(source.supply)} nach Abzug von Reservierungen und Mindestbestand</small></div>
          <div className="stock-item"><strong>Nach {name} · {stock.warehouse}</strong>
            <small>{display(stock.onHand)} im Lager · {display(stock.reserved)} reserviert</small></div>
        </div>
        <div className="stock-fields">
          <label>Quellplatz<select value={picked} disabled={busy} onChange={event => {
            setPicked(Number(event.currentTarget.value)); setInvalid(false); clear();
          }}>
            {options.map((entry, i) => <option key={i} value={i}>
              {entry.name} · {labelCaption(entry.row, stock.unit)}</option>)}
          </select></label>
          <label>Zielplatz<select name="target" required value={target?.id ?? ''} disabled={busy}
            onChange={event => { setTargetId(event.currentTarget.value); clear(); }}>
            {targets.length > 1 && <option value="">Zielplatz wählen…</option>}
            {targets.map(place => <option key={place.id} value={place.id}>{placeName(place)}</option>)}
          </select></label>
        </div>
        <p id="refill-limit" className="crm-muted" aria-live="polite">
          {options[picked].name} · {labelCaption(row, stock.unit)}.
          Für diese Buchung sind bis zu {display(maximum)} möglich.
          {maximum !== source.quantity && ' Weitere Plätze oder Kennzeichen können Sie anschließend einzeln buchen.'}</p>
        <div className="stock-fields">
          <label>Menge in {stock.unit}<input name="quantity" key={picked} ref={amount} inputMode="decimal" required
            pattern="[0-9]{1,9}([,.][0-9]{1,6})?" readOnly={busy || serial} defaultValue={decimalText(maximum)}
            aria-invalid={invalid || undefined} aria-describedby={invalid ? 'refill-error' : 'refill-limit'}
            enterKeyHint="next" onChange={() => { setInvalid(false); clear(); }}
            onKeyDown={event => {
              if (event.key === 'Enter' && !event.nativeEvent.isComposing && !busy) {
                event.preventDefault();
                if (event.currentTarget.reportValidity()) reason.current?.focus();
              }
            }} /></label>
          <label>Buchungsgrund<input name="reason" ref={reason} defaultValue={'Nachfüllung ' + stock.warehouse}
            autoComplete="off" maxLength={300} pattern=".*\S.*" required readOnly={busy} onChange={clear} /></label>
        </div>
        {invalid && <p id="refill-error" role="alert" className="storage-note">
          Die Menge muss größer als null sein und darf {display(maximum)} nicht überschreiten.</p>}
        <p>Die Bestätigung bucht den Abgang in {source.warehouse} und den Zugang in {stock.warehouse}
          {target && ' am Platz ' + placeName(target)}.</p>
        <div className="org-actions">
          <button type="button" className="craft-action primary" aria-disabled={busy} onClick={busy ? undefined :
            event => { if (event.currentTarget.form) confirm(event.currentTarget.form); }}>Umlagerung bestätigen</button>
          <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
        </div>
      </form>
    </Panel>
  </div>;
}
