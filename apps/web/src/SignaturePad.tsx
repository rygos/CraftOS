import { useRef, useState, type PointerEvent } from 'react';
import { PenLine, Trash2, Undo2 } from 'lucide-react';
import { point, type Drawing, type Point } from './approvals';

export function Strokes({ lines }: { lines: Drawing }) {
  return lines.map((row, i) => <polyline key={i} points={row.map(p => p.x + ',' + p.y).join(' ')}
    fill="none" stroke="currentColor" strokeWidth="3" strokeLinejoin="round" strokeLinecap="round" />);
}

export function SignaturePad({ lines, update, disabled }: {
  lines: Drawing; update: (next: Drawing) => void; disabled: boolean;
}) {
  const pointer = useRef<number | null>(null);
  const stroke = useRef<Point[]>([]);
  const [draft, render] = useState<Point[]>([]);
  function draw(row: Point[]) {
    stroke.current = row;
    render(row);
  }
  const [open, show] = useState(false);
  const [notice, explain] = useState('');
  const total = lines.reduce((sum, line) => sum + line.length, 0);
  const locate = (event: PointerEvent<SVGSVGElement>) =>
    point(event.clientX, event.clientY, event.currentTarget.getBoundingClientRect());

  function cancel() {
    pointer.current = null;
    draw([]);
  }
  function begin(event: PointerEvent<SVGSVGElement>) {
    if (disabled || pointer.current !== null || event.button !== 0 || !event.isPrimary) return;
    if (lines.length >= 32 || total >= 1599) {
      explain('Kein Platz für eine weitere Linie. Bitte die letzte Linie entfernen oder neu beginnen.');
      return;
    }
    pointer.current = event.pointerId;
    event.currentTarget.setPointerCapture(event.pointerId);
    draw([locate(event)]);
    explain('');
  }
  function add(event: PointerEvent<SVGSVGElement>, done: boolean) {
    if (event.pointerId !== pointer.current) return;
    const next = locate(event);
    const current = stroke.current;
    const previous = current.at(-1);
    const row = next.x === previous?.x && next.y === previous.y ? current : [...current, next];
    if (total + row.length > 1600) {
      cancel();
      explain('Die letzte Linie war zu lang. Bitte erneut zeichnen oder das Namensfeld verwenden.');
    } else if (done) {
      cancel();
      if (row.length >= 2) update([...lines, row]);
      else explain('Zum Zeichnen den Finger oder die Maus bewegen.');
    } else if (row !== current) draw(row);
  }
  return <div className="signature-pad">
    {!open ? <button type="button" className="craft-action" disabled={disabled} onClick={() => show(true)}>
      <PenLine size={17} aria-hidden="true" />Zeichnung ergänzen (optional)
    </button> : <>
      <p className="crm-muted">Hier mit Finger, Stift oder Maus zeichnen. Der eingegebene Name genügt auch allein.</p>
      <svg className="signature-sheet" viewBox="0 0 640 200" role="img" aria-label="Feld für die optionale Unterschrift"
        onPointerDown={begin} onPointerMove={event => add(event, false)} onPointerUp={event => add(event, true)}
        onPointerCancel={event => { if (pointer.current === event.pointerId) cancel(); }} onLostPointerCapture={event => { if (pointer.current === event.pointerId) cancel(); }}>
        <line x1="25" x2="615" y1="160" y2="160" stroke="var(--craft-control)" strokeDasharray="4 5" />
        <Strokes lines={lines} />
        {draft.length > 1 && <Strokes lines={[draft]} />}
      </svg>
      <div className="org-actions">
        <button type="button" className="craft-action" disabled={disabled || !lines.length}
          onClick={() => { update(lines.slice(0, -1)); explain(''); }}>
          <Undo2 aria-hidden="true" size={16} />Letzte Linie entfernen
        </button>
        <button type="button" className="craft-link" disabled={disabled}
          onClick={() => { update([]); cancel(); explain(''); show(false); }}>
          <Trash2 aria-hidden="true" size={16} />Ohne Zeichnung fortfahren
        </button>
      </div>
    </>}
    {notice && <p role="alert">{notice}</p>}
  </div>;
}
