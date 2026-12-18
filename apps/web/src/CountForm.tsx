import { useState } from 'react';
import { ClipboardCheck } from 'lucide-react';
import { difference, type CountAction, type CountFile, type CountLabel, type Scan } from './counts';
import { ActionButton, Panel } from './design';
import { markings } from './material';
import { decimal } from './prices';
import { field } from './sales';
import { decimalText } from './stock';
import type { WarehouseAction } from './warehouses';

export type CountTask = { action: 'count'; scan: Scan; label: CountLabel }
  | { action: CountAction; file: CountFile };
type Props = {
  path: string; caption: string; task: CountTask; busy: boolean; save: WarehouseAction;
  done: (file: CountFile) => Promise<void>; cancel: () => void;
};
const titles = { count: 'Bestand zählen', recount: 'Nachzählen', approve: 'Differenz freigeben', reject: 'Zählung verwerfen' };
const invalid = 'Prüfen Sie Menge, Kennzeichen und Begründung.';
const conflict = 'Der Stand hat sich geändert oder die Buchung ist gesperrt. Brechen Sie ab und prüfen Sie die offene Zählung.';

function Movement({ file, approve }: { file: CountFile; approve: boolean }) {
  const { latest, unit } = file.row;
  return <div className="stock-offer">
    <strong>Soll {decimalText(latest.expected)} {unit} · Gezählt {decimalText(latest.counted)} {unit}</strong>
    <div className="stock-figure">Differenz<strong>{difference(latest.difference)} {unit}</strong></div>
    <p>{approve ? 'Mit der Freigabe buchen Sie die Differenz am angegebenen Platz. Die Zählung ist danach abgeschlossen.'
      : 'Die Zählung wird endgültig geschlossen. Der Bestand bleibt unverändert.'}</p>
  </div>;
}

export function CountForm({ path, caption, task, busy, save, done, cancel }: Props) {
  const [requestId] = useState(() => crypto.randomUUID());
  const row = task.action === 'count' ? task.label : task.file.row;
  const serial = task.action === 'count' ? task.label.needsSerial : !!row.serial;
  const title = titles[task.action];
  const button = task.action === 'count' ? 'Zählung speichern' : task.action === 'recount' ? 'Nachzählung speichern'
    : task.action === 'reject' ? 'Zählung verwerfen'
    : task.file.row.latest.difference.startsWith('-') ? 'Abgang buchen' : 'Zugang buchen';

  function submit(data: FormData) {
    const base = { requestId, reason: field(data, 'reason') };
    const quantity = decimal(field(data, 'quantity'));
    if (task.action === 'count') {
      const { accountId, labelId, sequence, tracking } = task.label;
      save<CountFile>(path, { ...base, scan: task.scan, accountId, labelId, sequence, tracking, quantity,
        serial: field(data, 'serial') || undefined, batch: field(data, 'batch') || undefined },
      'Zählung gespeichert.', invalid, done, conflict);
      return;
    }
    const selected = path + '/' + task.file.row.id;
    const revision = task.file.row.latest.revision;
    if (task.action === 'recount') {
      save<CountFile>(selected + '/recounts', { ...base, revision, sequence: task.file.currentSequence, quantity },
        'Nachzählung gespeichert.', invalid, done, conflict);
      return;
    }
    save<CountFile>(selected + '/reviews', { ...base, revision, decision: task.action },
      task.action === 'approve' ? 'Differenz gebucht.' : 'Zählung verworfen.', 'Geben Sie eine Begründung an.', done, conflict);
  }

  return <Panel titleId="count-form" title={title} icon={ClipboardCheck} caption={caption} focusOnOpen>
    <form className="stock-form" onSubmit={event => event.preventDefault()}>
      <div className="stock-item"><strong>{row.article.name}</strong>
        <small>{row.article.number} · {row.article.variant}{markings(row) && ' · ' + markings(row)}</small>
      </div>
      {task.action === 'count' || task.action === 'recount' ? <>
        <p className="crm-muted">Zählen Sie den Eigenbestand am gewählten Platz einschließlich reservierter Ware.
          Lassen Sie Konsignationsware aus. Bei einer Abweichung prüft eine weitere Person die Differenz.</p>
        <div className="stock-fields">
          {task.action === 'count' && task.label.needsSerial && !row.serial &&
            <label>Seriennummer<input name="serial" required maxLength={64} readOnly={busy} /></label>}
          {task.action === 'count' && task.label.needsBatch && !row.batch &&
            <label>Charge<input name="batch" required maxLength={64} readOnly={busy} /></label>}
          {serial ? <label>Gezählt in {row.unit}<select name="quantity" required disabled={busy} defaultValue="">
            <option value="">Auswählen…</option><option value="1">1 · vorhanden</option><option value="0">0 · fehlt</option>
          </select></label> : <label>Gezählt in {row.unit}<input name="quantity" required readOnly={busy}
            inputMode="decimal" pattern="[0-9]{1,9}([,.][0-9]{1,6})?" /></label>}
        </div>
      </> : <Movement file={task.file} approve={task.action === 'approve'} />}
      <label>Begründung<input name="reason" maxLength={240} required pattern=".*\S.*" readOnly={busy} /></label>
      <div className="org-actions">
        <button className={task.action === 'reject' ? 'craft-action danger' : 'craft-action primary'} type="button"
          aria-disabled={busy} onClick={event => {
            const form = event.currentTarget.form;
            if (!busy && form?.reportValidity()) submit(new FormData(form));
          }}>{button}</button>
        <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton>
      </div>
    </form>
  </Panel>;
}
