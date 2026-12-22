import { useState } from 'react';
import { CalendarRange } from 'lucide-react';
import { ActionButton, Panel, Tag } from './design';
import { QualificationSelect } from './QualificationSelect';
import { dateLabel, timeLabel } from './calendar';
import type { BoardAccess, BoardPage, BoardSlot, Target } from './board';

type Props = {
  access: BoardAccess; page: BoardPage; company: string; slot: BoardSlot; initial: Target; busy: boolean;
  apply: (next: Target) => void; back: () => void; reload: () => void;
};

export function MoveEditor({ access, page, company, slot, initial, busy, apply, back, reload }: Props) {
  const [target, setTarget] = useState(initial);
  const { entry } = slot;
  const unchanged = target.day === slot.start && target.at === slot.at && target.branchId === entry.plan?.branchId &&
    target.employeeId === entry.employeeId && !target.requiredQualificationId;
  return <Panel titleId="board-move" title="Termin verschieben" icon={CalendarRange} caption={company} focusOnOpen>
    <div className="org-unit">
      <strong>{slot.title} · {slot.person}</strong>
      <span>{dateLabel(slot.start)} · {timeLabel(entry)} Uhr · Berlin</span>
      {entry.qualificationReview && <Tag tone="warning">Qualifikation erneut prüfen</Tag>}
      {entry.availabilityReview && <Tag tone="warning">Verfügbarkeit erneut prüfen</Tag>}
      <span>{slot.origin} → {slot.destination}</span>
    </div>
    {entry.count && entry.count > 1 ? <p>Nur diesen Termin der Serie verschieben.</p> : null}
    {entry.customerEvent && <p>Bei einem bestätigten Termin wird der Testkanal erneut geprüft.</p>}
    <form className="board-move" onSubmit={event => {
      event.preventDefault();
      if (!busy && !unchanged) apply(target);
    }}>
      <label>Neues Datum<input type="date" min="2000-01-01" max="2199-12-31" required readOnly={busy}
        value={target.day} onChange={event => setTarget({ ...target, day: event.currentTarget.value })} /></label>
      <label>Beginn in Berlin<input type="time" required readOnly={busy}
        value={target.at} onChange={event => setTarget({ ...target, at: event.currentTarget.value })} /></label>
      <label>Kalender<select value={target.employeeId ?? ''} disabled={busy || entry.plan?.private} onChange={event =>
        setTarget({ ...target, employeeId: event.currentTarget.value || null })}>
        {access.editCompany && <option value="">Betrieb</option>}
        {page.people.filter(p => p.active && p.canEdit || p.id === entry.employeeId).map(p =>
          <option value={p.id} key={p.id}>{p.name} · {p.number}</option>)}
      </select></label>
      <label>Einsatzort<select value={target.branchId ?? ''} disabled={busy} onChange={event =>
        setTarget({ ...target, branchId: event.currentTarget.value || null })}>
        <option value="">Alle Standorte</option>
        {page.branches.map(b => <option value={b.id} key={b.id}>{b.name}</option>)}
      </select></label>
      {entry.qualification && page.qualificationTypes && <QualificationSelect types={page.qualificationTypes}
        current={entry.qualification} busy={busy} value={target.requiredQualificationId}
        change={requiredQualificationId => setTarget({ ...target, requiredQualificationId })} />}
      <div className="org-actions">
        <button className="craft-action primary" aria-disabled={busy || unchanged}>Verschiebung speichern</button>
        <ActionButton disabled={busy} onClick={back}>Abbrechen</ActionButton>
        <ActionButton disabled={busy} onClick={reload}>Stand neu laden</ActionButton>
      </div>
    </form>
  </Panel>;
}
