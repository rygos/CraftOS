import { ArrowRight, CalendarDays, FileClock } from 'lucide-react';
import { changeStates, compareLines, money, shift, type Notice, type Work } from './contracts';
import { display } from './prices';
import { date, when } from './sales';
import { Tag } from './design';
import './contracts.css';

export function WorkSummary({ work, label, emphasis = false, marks }: {
  work: Work; label: string; emphasis?: boolean; marks?: string[];
}) {
  return <div className="contract-work" data-emphasis={emphasis}>
    <div className="tenant-row"><h3>{label}</h3>
      <span className="contract-date"><CalendarDays size={16} aria-hidden="true" />{work.delivery ? date(work.delivery) : 'Termin noch offen'}</span>
    </div>
    <ol>{work.lines.map((line, i) => <li key={i} className="tenant-row">
      <div className="org-unit"><strong>{i + 1}. {line.name}</strong>
        <small>{display(line.quantity)} {line.unit}
          {marks?.[i] && <span className="contract-change" data-kind={marks[i]}>{marks[i]}</span>}
        </small>
      </div>
      <span>{money(line.net, work.currency)}</span>
    </li>)}</ol>
    <div className="tenant-row"><span>Gesamt netto</span><strong>{money(work.net, work.currency)}</strong></div>
  </div>;
}

export function ChangeStatus({ item }: { item: Notice }) {
  const { status } = item;
  return <Tag tone={status === 'accepted' ? 'success' : status === 'pending' ? 'warning' : 'neutral'}>
    {changeStates[status]}</Tag>;
}

export function Comparison({ item, titled = false }: { item: Notice; titled?: boolean }) {
  const { answer, sheet, digest, withdrawnAt, sentAt } = item;
  const { previous, proposed, days, difference } = sheet;
  const { before, after } = compareLines(previous.lines, proposed.lines);
  return <div className="crm-stack contract-comparison">
    <div className="tenant-row">
      <div className="org-unit">{!titled && <strong>Nachtrag {sheet.number} · {sheet.title}</strong>}<span>{sheet.reason}</span></div>
      <ChangeStatus item={item} />
    </div>
    <div className="contract-difference">
      <span>Preisänderung netto <strong>{difference.startsWith('-') || difference === '0.00' ? '' : '+'}{money(difference, proposed.currency)}</strong></span>
      <span><FileClock aria-hidden="true" size={16} />{shift(days)}</span>
    </div>
    <div className="contract-side-by-side">
      <WorkSummary work={previous} marks={before} label={'Bisher · Stand ' + sheet.baseNumber} />
      <ArrowRight aria-hidden="true" size={18} />
      <WorkSummary work={proposed} marks={after} label={item.status === 'accepted' ? 'Vereinbart · Stand ' + (sheet.baseNumber + 1) : 'Vorschlag'} emphasis />
    </div>
    {answer && <div className="org-unit">
      <strong>{answer.accepted ? 'Angenommen' : 'Abgelehnt'} von {answer.name} am {when(answer.answeredAt)}</strong>
      {answer.comment && <span>{answer.comment}</span>}
    </div>}
    {withdrawnAt && <p>Zurückgezogen am {when(withdrawnAt)}. Der frühere Vertragsstand gilt weiter.</p>}
    <details><summary>Prüfnachweis</summary>
      <div className="org-unit">
        <span>{sheet.company} · {sheet.orderNumber} · {sheet.orderTitle}</span>
        {sentAt && <span>Im Portal bereitgestellt am {when(sentAt)}</span>}
        <small>Nachtrag {sheet.id}</small><small>Prüfsumme des Vergleichs (SHA-256)</small>
        <code>{digest}</code>
      </div>
    </details>
  </div>;
}
