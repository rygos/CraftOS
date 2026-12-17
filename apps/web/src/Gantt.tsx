import { CheckCircle2, Diamond, ListChecks, Circle } from 'lucide-react';
import { date } from './sales';
import { layout, spanText, taskTypes, type Schedule, type Scheduled } from './schedule';

type Props = { schedule: Schedule; choose: (row: Scheduled) => void; busy: boolean };

export function Gantt({ schedule, choose, busy }: Props) {
  const chart = layout(schedule);
  if (!chart) return null;
  const { labels, lines, links } = chart;
  const rows = new Map(lines.map(({ row }) => [row.task.id, row.task.title]));
  return <div className="gantt" role="group" aria-label="Gantt-Diagramm">
    <div className="gantt-axis" aria-hidden="true">
      <span>Vorgang · Phase</span>
      <div>{labels.map(label => <span key={label}>{label}</span>)}</div>
    </div>
    <div className="gantt-grid">
      <ol>
        {lines.map(({ row, phase, left, right, due }) => {
          const { task } = row;
          const Icon = task.done ? CheckCircle2 : task.kind === 'milestone' ? Diamond :
            task.kind === 'checklist' ? ListChecks : Circle;
          const previous = task.predecessors.map(id => rows.get(id)).filter(Boolean);
          return <li key={task.id}>
            <button type="button" className="gantt-row" disabled={busy} onClick={() => choose(row)}>
              <span className="gantt-name"><Icon size={16} aria-hidden="true" />
                <span><strong>{task.title}</strong><small>{phase.title}</small></span></span>
              <span className="sr-only">{taskTypes[task.kind]} öffnen</span>
              <span className="gantt-lane" aria-hidden="true">
                <span className="gantt-bar" data-kind={task.kind} data-done={task.done}
                  style={{ left: left * 100 + '%', width: (right - left) * 100 + '%' }} />
                {due !== null && <span className="gantt-due" style={{ left: due * 100 + '%' }} />}
              </span>
            </button>
            <span className="sr-only">{spanText(row)} · {task.done ? 'Erledigt' : 'Offen'}
              {previous.length > 0 && ' · Nach ' + previous.join(', ')}
              {row.contractDate && ' · Vertragsfrist ' + date(row.contractDate)}</span>
          </li>;
        })}
      </ol>
      <svg className="gantt-links" viewBox={'0 0 1000 ' + lines.length * 64} preserveAspectRatio="none"
        aria-hidden="true" focusable="false">
        {links.map(({ key, from, to, right, left }) => {
          const x = right * 1000, y = from * 64 + 32, target = left * 1000, center = to * 64 + 32;
          const sign = from < to ? 1 : -1;
          return <g key={key}>
            <path vectorEffect="non-scaling-stroke" d={`M${x} ${y}v${sign * 22}H${target}V${center - sign * 11}`} />
            <path vectorEffect="non-scaling-stroke"
              d={`M${target - 6} ${center - sign * 16}L${target} ${center - sign * 10}l6 ${-sign * 6}`} />
          </g>;
        })}
      </svg>
    </div>
    <div className="gantt-key">
      <span><i />Aufgabe</span><span><i data-kind="checklist" />Checkliste</span>
      <span><Diamond size={14} aria-hidden="true" />Meilenstein</span>
      <span><i data-kind="due" />Vertragsfrist</span>
    </div>
  </div>;
}
