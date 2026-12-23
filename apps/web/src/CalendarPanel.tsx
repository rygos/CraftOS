import { useState } from 'react';
import { Building2, CalendarDays, CheckCircle2, ChevronLeft, ChevronRight, CirclePlus, Clock3,
  LockKeyhole, Mail, Pencil, RefreshCw, Repeat2, XCircle } from 'lucide-react';
import type { StockControls } from './stock';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { byDay, calendarPath, dateLabel, dayInBerlin, defaultCalendar, deliveries, notices,
  shiftDay, statuses, timeLabel, tones, type Batch, type CalendarAccess, type CalendarEntry, type CalendarPage } from './calendar';
import { TestCalendars } from './TestCalendars';
import { AppointmentEditor } from './AppointmentEditor';
import './calendar.css';

type Props = StockControls & { access: CalendarAccess; first?: CalendarPage };
type View = { kind: 'agenda' } | { kind: 'edit'; original?: CalendarEntry }
  | { kind: 'cancel'; entry: CalendarEntry } | { kind: 'result'; rows: CalendarEntry[] };

function EntryInfo({ row, page }: { row: CalendarEntry; page: CalendarPage }) {
  const { plan, receipt } = row;
  const person = page.people.find(p => p.id === row.employeeId);
  const branch = page.branches.find(b => b.id === plan?.branchId);
  return <div className="calendar-info">
    <strong>{plan?.title ?? 'Belegt'}</strong>
    <span>{person ? person.name + ' · ' + person.number : 'Betrieb'}{branch && ' · ' + branch.name}</span>
    {row.qualificationReview && <Tag tone="warning">Qualifikation erneut prüfen</Tag>}
    {row.availabilityReview && <Tag tone="warning">Verfügbarkeit erneut prüfen</Tag>}
    {plan?.private && <span><LockKeyhole size={15} aria-hidden="true" />Privat</span>}
    {plan && plan.zone !== 'Europe/Berlin' && <span>{dateLabel(plan.day)} · {plan.at} Uhr · {plan.zone}</span>}
    {row.count && row.count > 1 ? <span><Repeat2 size={16} aria-hidden="true" />{row.position} von {row.count}
      {row.originalDay !== plan?.day && row.originalDay ? ' · ursprünglich ' + dateLabel(row.originalDay) : ''}</span> : null}
    {receipt && <div className="calendar-receipt">
      <span><Mail size={16} aria-hidden="true" />{notices[receipt.kind]} · {deliveries[receipt.status]}</span>
      {receipt.destination && <span>{receipt.destination}</span>}
      {receipt.message && <span>{receipt.message}</span>}
    </div>}
  </div>;
}

export function CalendarPanel(props: Props) {
  const { access, first, api, busy, run, clear } = props;
  const [company, setCompany] = useState(first ? access.companies[0].id : '');
  const [page, setPage] = useState(first);
  const [view, setView] = useState<View>({ kind: 'agenda' });
  const [filter, setFilter] = useState('');
  const [day, setDay] = useState(first?.from ?? '');
  const name = access.companies.find(c => c.id === company)?.name ?? '';

  function load(id: string, from?: string, keepDraft = false) {
    void run(async () => {
      const result = await api<CalendarPage>(calendarPath(id) + (from ? '?from=' + from : ''));
      if (id !== company || view.kind !== 'agenda' || (filter && filter !== 'company' &&
        !result.people.some(p => p.id === filter))) setFilter('');
      setCompany(id);
      setPage(result);
      if (!keepDraft) setDay(result.from);
      setView({ kind: 'agenda' });
    }, 'Kalender geladen.', undefined, { activity: 'Termine werden geladen …',
      conflict: 'Bitte laden Sie den Kalender neu.', interrupted: 'Kalender nicht erreichbar. Erneut laden.' });
  }

  function show(next: View) {
    if (!busy) { clear(); setView(next); }
  }

  function save(batch: Batch, original?: CalendarEntry) {
    if (busy) return;
    void run(async () => {
      const path = calendarPath(company);
      const rows = original
        ? [await api<CalendarEntry>(path + '/' + original.id, 'POST', {
          plan: batch.plan, revision: original.revision, requiredQualificationId: batch.requiredQualificationId
        })]
        : await api<CalendarEntry[]>(path, 'POST', batch);
      setView({ kind: 'result', rows });
    }, 'Kalender aktualisiert.', 'Bitte prüfen Sie die Eingabe. Bei der Zeitumstellung sind fehlende oder doppelte Uhrzeiten gesperrt.',
    { activity: 'Termin wird gespeichert …',
      conflict: 'Der Zeitraum ist belegt, eine Einsatzbedingung fehlt oder der Termin wurde verändert. Bitte prüfen und neu laden.',
      interrupted: 'Speicherung unbestätigt. Bitte vor einer Wiederholung den Kalender neu laden.' });
  }

  const picker = access.companies.length < 2 ? null : <label>Gesellschaft
    <select value={company} aria-disabled={busy} onChange={event => {
      if (!busy && event.currentTarget.value) load(event.currentTarget.value);
    }}>
      {!company && <option value="">Gesellschaft wählen…</option>}
      {access.companies.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
    </select></label>;

  if (!page) return <Panel titleId="calendar-select" title="Kalender öffnen" icon={Building2} focusOnOpen>
    {picker ?? <EmptyState>Für den Kalender benötigen Sie eine Gesellschaft.</EmptyState>}
  </Panel>;

  const back = () => show({ kind: 'agenda' });
  const reload = () => load(company, page.from);
  const selected = defaultCalendar(access, page, filter);
  if (view.kind === 'edit') return <AppointmentEditor {...props} company={name} page={page} original={view.original}
    selected={selected} save={save} cancel={back} reload={reload} />;
  if (view.kind === 'cancel') {
    const row = view.entry;
    return <Panel titleId="calendar-cancel" title="Diesen Termin absagen?" icon={XCircle} caption={name} focusOnOpen>
      <strong>{dateLabel(dayInBerlin(row.startUtc))} · {timeLabel(row)} Uhr</strong>
      <EntryInfo row={row} page={page} />
      <p>Die Absage bleibt im Kalender sichtbar. Weitere Termine der Serie bleiben bestehen.</p>
      {row.customerEvent && <p>Für bestätigte Kundentermine wird der Testkanal geprüft.</p>}
      <div className="org-actions"><ActionButton disabled={busy} onClick={back}>Beibehalten</ActionButton>
        <ActionButton data-destructive disabled={busy} onClick={() => save({ plan: { ...row.plan!, status: 'cancelled' },
          count: 1, everyWeeks: 1, requestId: row.id! }, row)}>Absage bestätigen</ActionButton>
        <ActionButton disabled={busy} onClick={reload}>Kalender neu laden</ActionButton></div>
    </Panel>;
  }
  if (view.kind === 'result') {
    const row = view.rows[0];
    const title = view.rows.length > 1 ? view.rows.length + ' Termine gespeichert' :
      row.plan?.status === 'cancelled' ? 'Termin abgesagt' : 'Termin gespeichert';
    return <Panel titleId="calendar-result" title={title} icon={CheckCircle2} caption={name} focusOnOpen>
      <strong>{dateLabel(dayInBerlin(row.startUtc))} · {timeLabel(row)} Uhr · Berlin</strong>
      <EntryInfo row={row} page={page} />
      {view.rows.length > 1 && <span>Letzter Termin am {dateLabel(dayInBerlin(view.rows.at(-1)!.startUtc))}</span>}
      <div className="org-actions"><ActionButton disabled={busy} onClick={() =>
        load(company, dayInBerlin(row.startUtc))}>Im Kalender anzeigen</ActionButton></div>
    </Panel>;
  }

  const groups = byDay(page.entries, filter);
  const previous = shiftDay(page.from, -page.days);
  const next = shiftDay(page.from, page.days);
  return <div className="calendar-area">
    <Panel titleId="calendar-agenda" title="Terminübersicht" icon={CalendarDays} focusOnOpen
      caption={name + ' · Ortszeit Berlin'} actions={<>
        <ActionButton disabled={busy} onClick={() => load(company, page.from, true)}>
          <RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
        {selected && <button className="craft-action primary" aria-disabled={busy}
          onClick={() => show({ kind: 'edit' })}><CirclePlus size={17} aria-hidden="true" />Termin anlegen</button>}</>}>
      <form className="calendar-filters" onSubmit={event => {
        event.preventDefault();
        if (!busy) load(company, day);
      }}>
        {picker}
        <label>Kalenderauswahl<select aria-disabled={busy} value={filter} onChange={event => {
          if (!busy) setFilter(event.currentTarget.value);
        }}>
          <option value="">Alle Kalender</option>
          {access.company && <option value="company">Betrieb</option>}
          {page.people.map(p => <option key={p.id} value={p.id}>{p.name} · {p.number}{p.active ? '' : ' · inaktiv'}</option>)}
        </select></label>
        <label>Ab dem<input type="date" required min="2000-01-01" max="2199-12-31" value={day}
          readOnly={busy} onChange={event => setDay(event.currentTarget.value)} /></label>
        <button className="craft-action" aria-disabled={busy}>Zeitraum anzeigen</button>
      </form>
      <div className="record-tools">
        <strong>{dateLabel(page.from)} – {dateLabel(shiftDay(next, -1))}</strong>
        <div className="org-actions">
          <ActionButton disabled={busy || previous < '2000-01-01'} onClick={() => load(company, previous)}>
            <ChevronLeft size={16} aria-hidden="true" />Zurück</ActionButton>
          <ActionButton disabled={busy} onClick={() => load(company)}>Heute</ActionButton>
          <ActionButton disabled={busy || next > '2199-12-31'} onClick={() => load(company, next)}>
            Weiter<ChevronRight size={16} aria-hidden="true" /></ActionButton>
        </div>
      </div>
      {groups.length === 0 && <EmptyState>Keine Termine in dieser Auswahl. Wählen Sie einen anderen Zeitraum.</EmptyState>}
      {groups.map(([date, entries]) => <section key={date} className="calendar-day" aria-label={dateLabel(date)}>
        <h3>{dateLabel(date)}</h3>
        <ul>{entries.map((row, i) => <li key={row.id ?? row.startUtc + i}>
          <div className="calendar-time"><Clock3 size={16} aria-hidden="true" />{timeLabel(row)}</div>
          <EntryInfo row={row} page={page} />
          <div className="org-actions">
            {row.plan && <Tag tone={tones[row.plan.status]}>{statuses[row.plan.status]}</Tag>}
            {row.canEdit && <>
              <ActionButton disabled={busy} aria-label={row.plan!.title + ' bearbeiten'}
                onClick={() => show({ kind: 'edit', original: row })}><Pencil size={15} aria-hidden="true" />Bearbeiten</ActionButton>
              <ActionButton disabled={busy} aria-label={row.plan!.title + ' absagen'}
                onClick={() => show({ kind: 'cancel', entry: row })}>Absagen</ActionButton>
            </>}
          </div>
        </li>)}</ul>
      </section>)}
    </Panel>
    {access.testCalendars && <TestCalendars key={company + page.from} company={company} page={page}
      api={api} busy={busy} run={run} />}
  </div>;
}
