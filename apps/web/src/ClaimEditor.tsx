import { useRef, useState } from 'react';
import { PackageOpen } from 'lucide-react';
import { claimLabels, claimPath, type ClaimEdit, type ClaimSheet, type Receipt } from './claims';
import { ActionButton, Panel } from './design';
import { address, documentLabel, quantity } from './goods';
import { decimal } from './prices';
import { euros, type Office } from './purchases';
import { field } from './sales';

type Props = Receipt & Office & {
  sheet: ClaimSheet; edit: ClaimEdit; cancel: () => void; done: (sheet: ClaimSheet) => void;
};

const messages = {
  open: ['Reklamation speichern', 'Reklamation erfasst. Der Bestand bleibt unverändert.'],
  dispatch: ['Rücksendung bestätigen', 'Rücksendung erfasst.'],
  credit: ['Zur Prüfung vorlegen', 'Gutschrift zur Prüfung vorgelegt.'],
  cancel: ['Zurückziehen bestätigen', 'Reklamation zurückgezogen.'],
  approve: ['Freigabe bestätigen', 'Gutschrift freigegeben. Es wurde keine Zahlung ausgelöst.'],
  decline: ['Ablehnung bestätigen', 'Gutschrift abgelehnt.']
};

export function ClaimEditor({ shipment: file, lot, place, sheet, edit, busy, api, company, run, cancel, done }: Props) {
  const reasonInput = useRef<HTMLInputElement>(null);
  const [requestId] = useState(() => crypto.randomUUID());
  const { kind } = edit;
  const [submit, success] = messages[kind];
  const unit = file.demand.unit;
  const path = claimPath(company, file, lot);
  const review = (edit.kind === 'approve' || edit.kind === 'decline') && edit.claim.history[0];
  const removal = kind === 'dispatch' && sheet.stocked;

  function save(form: HTMLFormElement) {
    if (busy || !form.reportValidity()) return;
    const data = new FormData(form);
    const reason = field(data, 'reason');
    const reference = field(data, 'reference');
    const send = (target: string, payload: object) => void run(async () => {
      done(await api<ClaimSheet>(target, 'POST', payload));
    }, success, 'Bitte prüfen Sie die Angaben. Mengen und Beträge müssen größer als null sein.', {
      activity: 'Reklamation wird gespeichert …',
      interrupted: 'Die Bestätigung fehlt. Sie können unverändert erneut bestätigen oder den Vorgang aktualisieren.',
      conflict: kind === 'open' ? 'Die Menge übersteigt den Rest der Lieferscheinzeile. Prüfen Sie die reklamierbare Menge.'
        : removal ? 'Der ursprüngliche Zugang ist nicht mehr frei oder der Vorgang hat sich geändert. Prüfen Sie Bestand und Reservierungen.'
          : kind === 'credit' ? 'Die Belegnummer ist bereits vergeben oder die Reklamation hat sich geändert.'
            : 'Der Stand hat sich geändert. Brechen Sie ab und aktualisieren Sie die Reklamation.'
    });
    if (edit.kind === 'open') return send(path, { requestId, quantity: decimal(field(data, 'quantity')), reason });
    const row = path + '/' + edit.claim.id;
    if (kind === 'dispatch') return send(row + '/returns', { reference });
    send(row + '/steps', {
      requestId, revision: edit.claim.history[0]?.revision ?? 0, action: kind, reason,
      ...(kind === 'credit' ? { reference, net: decimal(field(data, 'net')) } : {})
    });
  }

  return <Panel titleId={'claim-' + kind} title={claimLabels[kind]} icon={PackageOpen} focusOnOpen
    caption={file.number + ' · Position ' + file.position + ' · ' + file.demand.supplier}>
    <form className="purchase-form" onSubmit={event => {
      event.preventDefault();
      if (kind === 'open') save(event.currentTarget);
    }}>
      <div className="goods-context">
        <strong>{file.demand.article.name} · {documentLabel(lot)}</strong>
        <span>{address(place)}{lot.posting?.batch && ' · Charge ' + lot.posting.batch}
          {lot.posting?.serial && ' · Serie ' + lot.posting.serial}</span>
        {edit.kind === 'open' ? <span>Reklamierbar · {quantity(sheet.available, unit)}</span>
          : <span>{quantity(edit.claim.quantity, unit)} · {edit.claim.reason}</span>}
      </div>
      {kind === 'open' && <label>Menge in {unit}<input name="quantity" required inputMode="decimal"
        enterKeyHint="next" onKeyDown={event => {
          if (busy || event.key !== 'Enter' || event.nativeEvent.isComposing) return;
          event.preventDefault();
          if (event.currentTarget.reportValidity()) reasonInput.current?.focus();
        }} readOnly={busy || place.serial} pattern="[0-9]{1,9}([,.][0-9]{1,6})?" defaultValue={place.serial ? '1' : ''} /></label>}
      {(kind === 'dispatch' || kind === 'credit') && <div className="crm-fields">
        <label>{kind === 'credit' ? 'Gutschriftsnummer' : 'Rücksendebeleg'}
          <input name="reference" required readOnly={busy} maxLength={48} autoComplete="off"
            pattern="[A-Za-z0-9][A-Za-z0-9._\/\-]*" title="Buchstaben, Ziffern, Punkt, Unterstrich, Schrägstrich oder Bindestrich" /></label>
        {kind === 'credit' && <label>Nettobetrag in EUR<input name="net" required inputMode="decimal"
          readOnly={busy} pattern="[0-9]{1,12}([,.][0-9]{1,2})?" /></label>}
      </div>}
      {review && <div className="purchase-release">
        <strong>{review.reference} · {review.net && euros(review.net)} netto</strong>
        <span>{review.reason}</span>
      </div>}
      {kind !== 'dispatch' && <label>{kind === 'open' ? 'Reklamationsgrund' : 'Begründung'}
        <input ref={reasonInput} name="reason" readOnly={busy} required maxLength={300} pattern=".*\S.*" /></label>}
      <p className="purchase-copy">
        {edit.kind === 'dispatch' ? removal
          ? 'Sie buchen ' + quantity(edit.claim.quantity, unit) + ' aus Zugang Nr. ' + lot.posting?.sequence + ' aus. Der Abgang ist endgültig.'
          : 'Der Eingang wurde nicht eingelagert. Die Rücksendung ändert den Bestand nicht.'
          : kind === 'open' ? 'Der Bestand ändert sich erst mit einer Rücksendung bereits eingelagerter Ware.'
            : kind === 'cancel' ? 'Die Menge kann anschließend wieder reklamiert werden.'
              : kind === 'credit' ? 'Eine andere Person muss die Gutschrift prüfen.'
                : kind === 'decline' ? 'Nach der Ablehnung kann eine korrigierte Gutschrift erfasst werden.'
                  : 'Die Freigabe ist endgültig. Sie löst keine Zahlung aus.'}
      </p>
      <div className="org-actions">
        {kind === 'open'
          ? <button type="submit" className="craft-action primary" aria-disabled={busy}>{submit}</button>
          : <button type="button" className={'craft-action ' + (kind === 'cancel' || kind === 'decline' ? 'danger' : 'primary')}
              aria-disabled={busy} onClick={event => {
                if (event.currentTarget.form) save(event.currentTarget.form);
              }}>{removal ? 'Abgang buchen' : submit}</button>}
        <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
      </div>
    </form>
  </Panel>;
}
