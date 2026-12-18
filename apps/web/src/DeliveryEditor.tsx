import { useState } from 'react';
import { ClipboardCheck } from 'lucide-react';
import { ActionButton, Panel } from './design';
import { address, deliveryPath, documentLabel, quantity, type Delivery, type Lot, type Place } from './goods';
import { decimal } from './prices';
import { origin, type Office } from './purchases';
import { date, field } from './sales';

export type DeliveryEdit = { kind: 'receive' | 'date' } | { kind: 'check' | 'post'; lot: Lot; place: Place };
type Props = Office & {
  shipment: Delivery; edit: DeliveryEdit; cancel: () => void; done: (file: Delivery) => void;
};

const labels = {
  receive: ['Lieferung erfassen', 'Eingang speichern', 'Eingang erfasst. Die Qualitätsprüfung steht aus.'],
  date: ['Liefertermin ändern', 'Termin speichern', 'Liefertermin aktualisiert.'],
  check: ['Qualität prüfen', 'Prüfung speichern', 'Qualitätsprüfung gespeichert.'],
  post: ['Bestand übernehmen', 'Zugang buchen', 'Zugang im Lager gebucht.']
};

function ReceivingFields({ file, busy }: { file: Delivery; busy: boolean }) {
  const places = file.places.filter(p => p.writable);
  const serial = places[0]?.serial;
  return <>
    <div className="crm-fields">
      <label>Lieferschein<input name="slip" required readOnly={busy} maxLength={48} autoComplete="off"
        pattern="[A-Za-z0-9][A-Za-z0-9._\/\-]*" title="Buchstaben, Ziffern, Punkt, Unterstrich, Schrägstrich oder Bindestrich" /></label>
      <label>Zeile auf dem Lieferschein<input name="line" required readOnly={busy} inputMode="numeric"
        pattern="[1-9][0-9]{0,5}" maxLength={6} /></label>
      <label>Eingangsdatum<input name="arrived" type="date" defaultValue={file.today} required readOnly={busy}
        min={file.orderDate} max={file.today} /></label>
      <label>Menge in {file.demand.unit}<input name="quantity" required inputMode="decimal" readOnly={busy || serial}
        pattern="[0-9]{1,9}([,.][0-9]{1,6})?" defaultValue={serial ? '1' : ''} /></label>
    </div>
    <label>Zielplatz<select name="place" required disabled={busy} defaultValue={places.length === 1 ? places[0].placeId : ''}>
      <option value="">Platz wählen…</option>
      {places.map(p => <option key={p.placeId} value={p.placeId}>{address(p)}</option>)}
    </select></label>
    <label>Hinweis (optional)<input name="note" maxLength={500} readOnly={busy} /></label>
    <p className="purchase-copy">{serial && 'Seriengeräte einzeln erfassen. '}
      Prüfen Sie die Ware vor der Übernahme. Der Eingang allein ändert den Bestand nicht.</p>
  </>;
}

function InspectionFields({ lot, busy, decision, choose }: {
  lot: Lot; busy: boolean; decision: string; choose: (value: string) => void;
}) {
  return <>
    {lot.status === 'blocked' && <p>Gesperrt · {lot.checks[0].reason}</p>}
    <label>Prüfergebnis<select name="decision" value={decision} onChange={event => choose(event.currentTarget.value)}
      disabled={busy} required>
      <option value="">Ergebnis wählen…</option>
      {lot.status === 'review' && <option value="blocked">Sperren</option>}
      <option value="accepted">Freigeben</option>
      <option value="rejected">Abweisen</option>
    </select></label>
    <p className="purchase-copy" aria-live="polite">
      {decision === 'accepted' ? 'Die Freigabe ist endgültig. Den Zugang können Sie anschließend separat buchen.'
        : decision === 'rejected' ? 'Die Abweisung ist endgültig. Die Menge wird wieder beim Lieferanten erwartet.'
          : decision === 'blocked' ? 'Die Ware bleibt gesperrt, bis sie erneut geprüft wurde.'
            : 'Eine gesperrte Lieferung kann später erneut geprüft werden.'}
    </p>
  </>;
}

export function DeliveryEditor({ shipment: file, edit, busy, api, company, run, cancel, done }: Props) {
  const [requestId] = useState(() => crypto.randomUUID());
  const [decision, choose] = useState('');
  const reject = edit.kind === 'check' && decision === 'rejected';
  const [title, button, success] = labels[edit.kind];
  const { demand } = file;
  const path = deliveryPath(company, file.orderId, demand.id);

  function save(form: HTMLFormElement) {
    if (busy || !form.reportValidity()) return;
    const data = new FormData(form);
    const reason = field(data, 'reason');
    const send = (target: string, payload: object) => void run(async () => {
      done(await api<Delivery>(path + target, 'POST', payload));
    }, success, edit.kind === 'receive' ? 'Prüfen Sie Lieferschein, Zeile, Datum und Menge.'
      : edit.kind === 'date' ? 'Wählen Sie einen anderen Liefertermin und geben Sie eine Begründung an.'
        : 'Bitte prüfen Sie die Angaben zur Lieferung.', {
      conflict: edit.kind === 'receive' ? 'Die Menge ist zu hoch oder die Lieferscheinzeile wurde bereits erfasst.'
        : 'Stand geändert oder Buchung gesperrt. Brechen Sie ab und aktualisieren Sie die Position.',
      interrupted: 'Die Bestätigung fehlt. Prüfen Sie vor der Wiederholung den Eingang und den Buchungsstand.',
      activity: 'Wareneingang wird gespeichert …'
    });
    if (edit.kind === 'receive') return send('/receipts', {
      requestId, slip: field(data, 'slip'), slipLine: Number(field(data, 'line')), placeId: field(data, 'place'),
      quantity: decimal(field(data, 'quantity')), arrivedOn: field(data, 'arrived'), note: field(data, 'note') || null
    });
    if (edit.kind === 'date') return send('/dates', {
      revision: file.promises[0]?.revision ?? 0, expectedOn: field(data, 'expected'), reason
    });
    if ('lot' in edit) {
      const row = '/receipts/' + edit.lot.id;
      const revision = edit.lot.checks[0]?.revision ?? 0;
      if (edit.kind === 'check') return send(row + '/checks', { revision, decision: field(data, 'decision'), reason });
      send(row + '/postings', { revision, serial: field(data, 'serial') || null, batch: field(data, 'batch') || null });
    }
  }

  return <Panel titleId={'goods-' + edit.kind} title={title} icon={ClipboardCheck} focusOnOpen
    caption={file.number + ' · Position ' + file.position + ' · ' + demand.supplier}>
    <form className="purchase-form" onSubmit={event => event.preventDefault()}>
      <div className="goods-context">
        <strong>{demand.article.name} · {origin(demand)}</strong>
        {'lot' in edit ? <span>{documentLabel(edit.lot)} · {address(edit.place)} · {quantity(edit.lot.quantity, demand.unit)}</span>
          : <span>Noch offen · {quantity(file.remaining, demand.unit)} · Liefertermin {date(file.expectedOn)}</span>}
      </div>
      {edit.kind === 'receive' && <ReceivingFields file={file} busy={busy} />}
      {edit.kind === 'date' && <label>Neuer Liefertermin<input type="date" name="expected" required
        defaultValue={file.expectedOn} min={file.orderDate} max="9998-12-31" readOnly={busy} /></label>}
      {edit.kind === 'check' && <InspectionFields lot={edit.lot} busy={busy} decision={decision} choose={choose} />}
      {(edit.kind === 'date' || edit.kind === 'check') &&
        <label>Begründung<input name="reason" readOnly={busy} required maxLength={300} pattern=".*\S.*" /></label>}
      {edit.kind === 'post' && <>
        {edit.place.serial && <label>Seriennummer<input name="serial" required maxLength={64} readOnly={busy} pattern=".*\S.*" /></label>}
        {edit.place.batch && <label>Charge<input name="batch" required maxLength={64} readOnly={busy} pattern=".*\S.*" /></label>}
        <p>Diese Buchung erhöht den Eigenbestand am angegebenen Zielplatz um {quantity(edit.lot.quantity, demand.unit)}.</p>
      </>}
      <div className="org-actions">
        <button type="button" className={reject ? 'craft-action danger' : 'craft-action primary'} aria-disabled={busy} onClick={event => {
          if (event.currentTarget.form) save(event.currentTarget.form);
        }}>{reject ? 'Lieferung abweisen' : button}</button>
        <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
      </div>
    </form>
  </Panel>;
}
