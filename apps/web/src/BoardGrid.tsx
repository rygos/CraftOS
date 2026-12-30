import { useState, type DragEvent } from 'react';
import { GripVertical, LockKeyhole, Plus } from 'lucide-react';
import { dateLabel, shiftDay, statuses, timeLabel } from './calendar';
import { daySlots, inRange, smallDate, targetFor, type BoardSlot, type Scale, type Target } from './board';

type GridProps = {
  from: string; days: number; scale: Scale; slots: BoardSlot[]; busy: boolean;
  plan?: (hour: number) => void;
  openDay: (day: string) => void; choose: (entry: BoardSlot, target: Target) => void;
};

function SlotText({ slot }: { slot: BoardSlot }) {
  const { entry, title, person, origin, destination, continuation } = slot;
  const status = entry.plan && statuses[entry.plan.status];
  return <>
    <span className="board-time">{continuation ? 'Fortsetzung · ' : ''}{timeLabel(entry)}</span>
    <strong>{title}</strong>
    <span>{person}</span>
    {entry.plan && <span>{origin} → {destination}</span>}
    {status && <span>{status}</span>}
    {entry.qualificationReview && <strong>Qualifikation erneut prüfen</strong>}
    {entry.availabilityReview && <strong>Verfügbarkeit erneut prüfen</strong>}
  </>;
}

export function BoardGrid({ from, days, scale, slots, busy, plan, openDay, choose }: GridProps) {
  const [drag, setDrag] = useState<BoardSlot>();
  const [over, setOver] = useState('');
  function reset() { setDrag(undefined); setOver(''); }
  function block(slot: BoardSlot, index: number) {
    const { entry } = slot;
    const token = entry.id ?? entry.startUtc + ':' + index;
    if (!entry.canEdit || !entry.id || !entry.plan) return <div key={token} className="board-block board-locked">
      <LockKeyhole size={15} aria-hidden="true" /><SlotText slot={slot} />
    </div>;
    return <button key={token} type="button" className="board-block" draggable={!busy} aria-disabled={busy}
      data-status={entry.plan.status}
      onClick={() => { if (!busy) choose(slot, targetFor(slot)); }}
      onDragStart={event => {
        if (busy) { event.preventDefault(); return; }
        event.dataTransfer.effectAllowed = 'move';
        event.dataTransfer.setData('application/x-craftos-appointment', entry.id!);
        setDrag(slot);
      }} onDragEnd={reset}>
      <GripVertical size={16} aria-hidden="true" /><SlotText slot={slot} />
      <span className="board-instruction">Termin vom {dateLabel(slot.start)} verschieben</span>
    </button>;
  }

  function drop(day: string, hour?: number) {
    const key = day + (hour == null ? '' : '-' + hour);
    return {
      'data-placement': key,
      'data-target': over === key || undefined,
      onDragOver(event: DragEvent) {
        if (busy || !drag) return;
        event.preventDefault();
        event.dataTransfer.dropEffect = 'move';
        setOver(key);
      },
      onDragLeave(event: DragEvent) {
        if (!(event.relatedTarget instanceof Node && event.currentTarget.contains(event.relatedTarget)))
          setOver(value => value === key ? '' : value);
      },
      onDrop(event: DragEvent) {
        event.preventDefault();
        const match = drag && event.dataTransfer.getData('application/x-craftos-appointment') === drag.entry.id;
        reset();
        if (!busy && drag && match) choose(drag, targetFor(drag, day, hour));
      }
    };
  }

  if (scale === 'day') {
    const list = daySlots(slots, from);
    const start = (s: BoardSlot) => s.continuation ? 0 : Number(s.at.slice(0, 2));
    const begin = Math.min(7, ...list.map(start));
    const end = Math.max(18, ...list.map(start));
    return <div className="board-hours">
      {Array.from({ length: end - begin + 1 }, (_, i) => i + begin).map(hour => {
        const time = String(hour).padStart(2, '0') + ':00';
        return <div key={hour} className="board-hour" {...drop(from, hour)}>
          {plan ? <button type="button" className="board-start" aria-disabled={busy}
            aria-label={time + ' Uhr · Einsatz planen'} onClick={() => { if (!busy && !drag) plan(hour); }}>
            {time}<Plus size={16} aria-hidden="true" />
          </button> : <span>{time}</span>}
          <div className="board-stack">{list.filter(slot => start(slot) === hour).map(block)}</div>
        </div>;
      })}
    </div>;
  }
  const dates = Array.from({ length: days }, (_, i) => shiftDay(from, i)).filter(inRange);
  return <div className={'board-grid board-' + scale}>
    {dates.map((day, i) => {
      const current = daySlots(slots, day);
      const weekday = new Date(day + 'T12:00Z').getUTCDay() || 7;
      return <section className="board-day" key={day} aria-label={dateLabel(day)}
        data-first={i === 0 ? weekday : undefined} {...drop(day)}>
        <button type="button" className="board-date" aria-disabled={busy}
          aria-label={smallDate(day) + ' ' + day.slice(0, 4) + ' öffnen'} onClick={() => { if (!busy) openDay(day); }}>
          {smallDate(day)}
        </button>
        {current.length ? current.map(block) : <span className="board-empty">Keine Termine</span>}
      </section>;
    })}
  </div>;
}
