import { ArrowRight, ArrowUp, BellRing, ChevronRight, Clock3, FileText } from 'lucide-react';
import type { CustomerKind } from './customers';
import { count, formatDay, inSixDays, quoteState, type CustomerCount, type QuoteOverview, type Upcoming } from './dashboard';
import type { QuoteRow } from './quotes';
import { date } from './sales';
import { Tag } from './design';

type Disabled = { busy: boolean };

export function Indicators({ overview, queue, through }: {
  overview: QuoteOverview; queue?: Upcoming; through: string;
}) {
  const last = formatDay(inSixDays(through), { day: 'numeric', month: 'long' });
  return <dl className="indicators">
    <div className="indicator">
      <dt><FileText size={18} aria-hidden="true" />Angebote gesamt</dt>
      <dd><strong>{count(overview.total)}</strong><span>Jeweils letzter Stand</span></dd>
    </div>
    <div className="indicator">
      <dt><Clock3 size={18} aria-hidden="true" />In der Angebotsfrist</dt>
      <dd><strong>{count(overview.active)}</strong><span>{count(overview.expiring)} enden bis {last}</span></dd>
    </div>
    {queue ? <div className="indicator">
      <dt><BellRing size={18} aria-hidden="true" />Meine Wiedervorlagen</dt>
      <dd><strong>{count(queue.total)}</strong><span>Bis {last}</span></dd>
    </div> : null}
  </dl>;
}

export function RecentQuotes({ recent, through, show, busy }: Disabled & {
  recent: QuoteRow[]; through: string; show: (row?: QuoteRow) => void;
}) {
  return <section className="craft-panel latest-quotes" aria-labelledby="recent-title">
    <div className="dashboard-section-title">
      <h2 id="recent-title">Zuletzt bearbeitet</h2>
      <button type="button" className="dashboard-link" disabled={busy} onClick={() => show()}>
        Alle Angebote <ArrowRight size={16} aria-hidden="true" />
      </button>
    </div>
    {recent.length ? <table>
      <thead><tr><th>Angebot</th><th>Stand</th><th>Gültig bis</th><th>Status</th></tr></thead>
      <tbody>{recent.map(row => {
        const status = quoteState(row, through);
        return <tr key={row.id}>
          <th scope="row"><button type="button" disabled={busy} onClick={() => show(row)}>{row.title}</button></th>
          <td data-label="Stand ">{row.revision}</td>
          <td data-label="Bis "><time dateTime={row.validUntil}>{date(row.validUntil)}</time></td>
          <td><Tag tone={status.tone}>{status.text}</Tag></td>
        </tr>;
      })}</tbody>
    </table> : <p className="dashboard-empty">Für diese Gesellschaft gibt es noch keine Angebote.</p>}
  </section>;
}

export function CustomersByKind({ items, show, busy }: Disabled & {
  items: CustomerCount[]; show: (kind?: CustomerKind) => void;
}) {
  const total = items.reduce((sum, item) => sum + item.count, 0);
  const segments = (['business', 'private', 'prospect'] as const).map(kind => ({
    kind, count: items.find(item => item.kind === kind)?.count ?? 0
  }));
  return <section className="craft-panel customer-mix" aria-labelledby="customers-title">
    <div className="dashboard-section-title">
      <h2 id="customers-title">Kundenstruktur</h2>
      <button type="button" className="dashboard-link" disabled={busy} onClick={() => show()}>Alle Kunden <ArrowRight size={16} aria-hidden="true" /></button>
    </div>
    {!total ? <p className="dashboard-empty">Im aktiven Kundenstamm gibt es noch keine Einträge.</p> :
      <div className="mix-contents">
        <div className="mix-donut">
          <svg viewBox="0 0 128 128" aria-hidden="true" fill="none">
            {segments.map((item, index) => {
              const length = item.count * 100 / total;
              const offset = segments.slice(0, index).reduce((sum, row) => sum + row.count, 0) * 100 / total;
              const gap = length === 100 ? 0 : Math.min(length / 3, 1.1);
              return item.count > 0 && <circle key={item.kind} className={'mix-' + item.kind} cx="64" cy="64"
                r="54" strokeWidth="17" pathLength={100} strokeDasharray={length - gap + ' 100'}
                strokeDashoffset={-offset} transform="rotate(-90 64 64)" />;
            })}
          </svg>
          <div><strong>{count(total)}</strong><span>Einträge</span></div>
        </div>
        <ul>{segments.map(item => <li key={item.kind}>
          <button type="button" disabled={busy} onClick={() => show(item.kind)}>
            <span className={'key-dot mix-' + item.kind} aria-hidden="true" />
            <span>{{ business: 'Geschäftskunden', private: 'Privatkunden', prospect: 'Interessenten' }[item.kind]}</span>
            <strong>{count(item.count)}</strong>
            <ChevronRight size={15} aria-hidden="true" />
          </button>
        </li>)}</ul>
      </div>}
  </section>;
}

export function MyFollowUps({ queue, through, show, busy }: Disabled & {
  queue: Upcoming; through: string; show: (id: string) => void;
}) {
  return <section className="craft-panel personal-queue" aria-labelledby="due-title">
    <div className="dashboard-section-title">
      <h2 id="due-title" tabIndex={-1}>Meine nächsten Wiedervorlagen</h2>
      <p>{queue.items.length < queue.total && 'Erste ' + queue.items.length + ' von ' + count(queue.total) + ' · '}Bis {date(inSixDays(through))}</p>
    </div>
    {!queue.items.length ? <p className="dashboard-empty">Keine fälligen Wiedervorlagen in den nächsten sieben Tagen.</p> :
      <ul>{queue.items.map(item => <li key={item.id}>
        <button type="button" disabled={busy} onClick={() => show(item.customerId)}>
          <time dateTime={item.due} className={item.due < through ? 'overdue' : undefined}>
            <strong>{formatDay(item.due, { day: '2-digit' })}</strong>
            {formatDay(item.due, { month: 'short' }).replace('.', '')}
          </time>
          <span><strong>{item.title}</strong><span>{item.customer}</span></span>
          <span className="due-text">{item.due === through ? 'Heute' : item.due < through ? 'Überfällig' : date(item.due)}</span>
          <ChevronRight size={17} aria-hidden="true" />
        </button>
      </li>)}</ul>}
    {queue.items.length > 0 && <button type="button" className="dashboard-link" disabled={busy}
      onClick={() => document.getElementById('due-shortcut')?.focus()}>
      <ArrowUp size={16} aria-hidden="true" />Zurück zum Schnellzugriff
    </button>}
  </section>;
}
