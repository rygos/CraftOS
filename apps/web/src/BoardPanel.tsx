import { useLayoutEffect, useRef, useState } from 'react';
import { CalendarRange, Check, CheckCircle2, ChevronLeft, ChevronRight, RefreshCw } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import type { StockControls } from './stock';
import { calendarPath, dateLabel, dayInBerlin, deliveries, shiftDay, statuses, timeLabel, tones,
  type CalendarEntry } from './calendar';
import { boardUrl, inRange, neighboring, planningBranch, planningWindow, scales, slots, type BoardAccess, type BoardPage, type BoardSlot,
  type Scale, type Target } from './board';
import { BoardGrid } from './BoardGrid';
import { MoveEditor } from './MoveEditor';
import { RoutePreviewPanel } from './RoutePreviewPanel';
import { BookedDispatch, type BookingSession } from './BookedDispatch';
import type { BoardSession } from './boardSession';
import { capacityPath, type ResourcePage, type WorkRequest } from './resources';
import { PlanWork } from './PlanWork';
import './board.css';

type Props = StockControls & { access: BoardAccess; first?: BoardPage; dispatch?: BoardSession };
type View = { kind: 'overview' } | { kind: 'route' } | { kind: 'move'; slot: BoardSlot; target: Target }
  | { kind: 'plan'; capacity: ResourcePage; initialBranch: string; exit: AbortController;
      forBooking?: (endUtc: string) => BookingSession }
  | { kind: 'booked'; entry: CalendarEntry; work: WorkRequest; session?: BookingSession }
  | { kind: 'saved' | 'conflict'; entry: CalendarEntry };
const today = () => dayInBerlin(new Date());
const readHints = { activity: 'Plantafel wird geladen …', conflict: 'Bitte laden Sie den Stand erneut.',
  interrupted: 'Verbindung unterbrochen. Versuchen Sie es erneut.' };

// End the entire protected view with its personal lease, including the booking
// result. A later, independently authenticated board starts with an empty view.
export function BoardPanel(props: Props) {
  const { dispatch } = props;
  const [ended, setEnded] = useState(false);
  useLayoutEffect(() => {
    if (!dispatch) return;
    const close = () => setEnded(true);
    dispatch.signal.addEventListener('abort', close, { once: true });
    const timer = window.setTimeout(close, Math.max(0, dispatch.deadline - Date.now()));
    return () => {
      dispatch.signal.removeEventListener('abort', close);
      window.clearTimeout(timer);
    };
  }, [dispatch]);
  if (dispatch && (ended || !dispatch.current())) return <EmptyState>Bitte öffnen Sie die Plantafel erneut.</EmptyState>;
  return <BoardContent {...props} />;
}

function BoardContent({ access, first, api, busy, run, clear, dispatch }: Props) {
  const booking = useRef<AbortController | null>(null);
  useLayoutEffect(() => () => booking.current?.abort(), []);
  const [company, setCompany] = useState(first ? access.companies[0].id : '');
  const [page, setPage] = useState(first);
  const [view, setView] = useState<View>({ kind: 'overview' });
  const [scale, setScale] = useState<Scale>('week');
  const [day, setDay] = useState(today);
  const [draft, setDraft] = useState(day);
  const [branch, setBranch] = useState('');
  const [term, setTerm] = useState('');
  const name = access.companies.find(c => c.id === company)?.name ?? '';

  const [uncertain, setUncertain] = useState(false);
  useLayoutEffect(() => {
    setUncertain(dispatch?.displayCompany(company) ?? false);
  }, [dispatch, company]);
  const warning = uncertain && dispatch?.current() &&
    <p role="alert">Änderung möglicherweise gespeichert. Vor erneutem Versuch den aktuellen Stand prüfen.</p>;

  function load(value: string, next = scale, id = company, keepDraft = false) {
    if (busy || !inRange(value)) return;
    booking.current?.abort();
    void run(async () => {
      const current = await api<BoardPage>(boardUrl(id, value, next));
      if (company !== id || view.kind !== 'overview') { setTerm(''); setBranch(''); }
      else if (branch && branch !== 'all' && !current.branches.some(b => b.id === branch)) setBranch('');
      if (company !== id) setUncertain(false);
      setCompany(id);
      setPage(current);
      setDay(value);
      setScale(next);
      if (!keepDraft) setDraft(value);
      setView({ kind: 'overview' });
    }, 'Plantafel geladen.', undefined, readHints);
  }

  const canPlan = access.dispatch && access.editDispatch && access.companies.some(c => c.id === company) &&
    page && Array.isArray(page.qualificationTypes) && !!planningWindow(page, day);

  function plan(hour?: number) {
    if (busy || !canPlan || !page || view.kind !== 'overview') return;
    const window = planningWindow(page, day, hour);
    if (!window) return;
    void run(async () => {
      const capacity = await api<ResourcePage>(capacityPath(company, window));
      if (!Array.isArray(capacity.qualificationTypes)) throw 403;
      const current = capacity.window;
      if (current?.day !== window.day || current.at !== window.at || current.minutes !== window.minutes) throw 409;
      booking.current?.abort();
      const exit = booking.current = new AbortController();
      // Capture the company and generation before PlanWork opens. Never rebind a late booking.
      const forBooking = dispatch?.current()
        ? (endUtc: string) => dispatch.bind(company, endUtc, exit.signal) : undefined;
      setView({ kind: 'plan', capacity, exit, forBooking,
        initialBranch: planningBranch(branch, page.branches, capacity.branches) });
    }, 'Ressourcen geladen.', undefined, { ...readHints, activity: 'Ressourcen werden geladen …' });
  }

  function apply(slot: BoardSlot, target: Target) {
    const path = calendarPath(company) + '/' + slot.entry.id;
    void run(async () => {
      try {
        const entry = await api<CalendarEntry>(path + '/move', 'POST', { revision: slot.entry.revision, ...target });
        setView({ kind: 'saved', entry });
      } catch (reason) {
        if (reason === 409) {
          const entry = await api<CalendarEntry>(path);
          setView({ kind: 'conflict', entry });
        }
        throw reason;
      }
    }, 'Verschiebung gespeichert.', 'Prüfen Sie Datum und Uhrzeit. Doppelte und fehlende Ortszeiten sind gesperrt.', {
      activity: 'Verschiebung wird geprüft …',
      conflict: 'Die Verschiebung wurde nicht übernommen. Prüfen Sie den Stand, die Belegung und die Einsatzbedingungen.',
      interrupted: 'Antwort fehlt. Bitte laden Sie vor einer weiteren Änderung den Stand neu.'
    });
  }

  const picker = access.companies.length < 2 ? null : <label>Gesellschaft
    <select value={company} aria-disabled={busy} onChange={event => {
      if (event.currentTarget.value) load(day, scale, event.currentTarget.value);
    }}>
      {!company && <option value="">Gesellschaft wählen…</option>}
      {access.companies.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
    </select></label>;

  if (!page) return <Panel titleId="board-select" title="Plantafel öffnen" icon={CalendarRange} focusOnOpen>
    {picker ?? <EmptyState>Für die Plantafel benötigen Sie eine Gesellschaft.</EmptyState>}
  </Panel>;

  if (view.kind === 'plan') return canPlan ? <PlanWork initialBranch={view.initialBranch}
    company={{ id: company, name }} page={view.capacity}
    api={api} busy={busy} run={run} clear={clear}
    back={() => { view.exit.abort(); clear(); setView({ kind: 'overview' }); }}
    booked={(entry, slot, work, requestId) => {
      if (view.exit.signal.aborted || booking.current !== view.exit) return;
      const session = entry.seriesId === requestId && entry.plan?.zone === 'Europe/Berlin' &&
        entry.plan.day === slot.day &&
        entry.plan.at === slot.at && entry.plan.minutes === slot.minutes &&
        view.capacity.branches.some(b => b.id === work.branchId) ? view.forBooking?.(entry.endUtc) : undefined;
      setView({ kind: 'booked', entry, work, session });
    }} reload={() => load(day)} /> :
    <EmptyState>Die Einsatzplanung steht nicht mehr zur Verfügung.</EmptyState>;

  if (view.kind === 'route') return <RoutePreviewPanel company={company} name={name} day={day}
    api={api} busy={busy} run={run} clear={clear} back={() => { clear(); setView({ kind: 'overview' }); }} />;

  if (view.kind === 'move') return <MoveEditor access={access} initial={view.target} slot={view.slot}
    company={name} page={page} busy={busy} apply={target => apply(view.slot, target)}
    back={() => { clear(); setView({ kind: 'overview' }); }} reload={() => load(day)} />;

  if (view.kind !== 'overview') {
    const row = view.entry;
    const validDay = dayInBerlin(row.startUtc);
    const person = page.people.find(p => p.id === row.employeeId);
    const site = page.branches.find(b => b.id === row.plan?.branchId);
    const result = view.kind === 'saved' ? 'Termin verschoben' : view.kind === 'booked' ? 'Einsatz gebucht' : 'Aktueller Termin';
    return <Panel titleId="board-result" title={result}
      icon={view.kind === 'conflict' ? CalendarRange : CheckCircle2} caption={name} focusOnOpen>
      <div className="org-unit">
        <strong>{row.plan?.title} · {person?.name ?? (row.employeeId ? 'Personal' : 'Betrieb')}</strong>
        <span>{dateLabel(validDay)} · {timeLabel(row)} Uhr · Berlin</span>
        <span>{site?.name ?? (row.plan?.branchId ? 'Zugewiesener Standort' : 'Alle Standorte')}</span>
        {row.plan && <Tag tone={tones[row.plan.status]}>{statuses[row.plan.status]}</Tag>}
        {row.qualificationReview && <Tag tone="warning">Qualifikation erneut prüfen</Tag>}
        {row.availabilityReview && <Tag tone="warning">Verfügbarkeit erneut prüfen</Tag>}
        {row.receipt && <span>{deliveries[row.receipt.status]}</span>}
        {row.plan?.status === 'cancelled' && <p>Der Termin ist abgesagt und belegt keine Zeit mehr.</p>}
      </div>
      {warning}
      {view.kind === 'booked' && canPlan && dispatch && view.session &&
        <BookedDispatch busy={busy} session={view.session}
          unconfirmed={() => {
            dispatch.remember(company);
            if (dispatch.current()) setUncertain(true);
          }} context={{
          actorId: dispatch.actorId, tenantId: dispatch.tenantId, owner: dispatch.owner,
          companyId: company, access, rights: dispatch.rights, page, outcome: view
        }} />}
      <div className="org-actions"><ActionButton disabled={busy} onClick={() => load(validDay)}>Zur Plantafel</ActionButton></div>
    </Panel>;
  }

  const all = slots(page, '', '');
  const visible = slots(page, branch, term);
  const prev = neighboring(day, scale, -1);
  const next = neighboring(day, scale, 1);
  const filtered = Boolean(term || branch);
  return <Panel titleId="board-period" title={page.days === 1 ? dateLabel(page.from) :
    dateLabel(page.from) + ' – ' + dateLabel(shiftDay(page.from, page.days - 1))}
    caption={name + ' · Ortszeit Berlin'} icon={CalendarRange} focusOnOpen
    actions={<div className="org-actions board-scales">
      {(Object.keys(scales) as Scale[]).map(mode => <ActionButton key={mode} aria-pressed={scale === mode}
        disabled={busy} onClick={() => { if (mode !== scale) load(day, mode); }}>
          {scale === mode && <Check size={16} aria-hidden="true" />}{scales[mode]}
        </ActionButton>)}
    </div>}>
    {warning}
    <div className="record-tools">
      <div className="org-actions">
        <ActionButton disabled={busy || !inRange(prev)} onClick={() => load(prev)}>
          <ChevronLeft size={16} aria-hidden="true" />Zurück</ActionButton>
        <ActionButton disabled={busy} onClick={() => load(today())}>Heute</ActionButton>
        <ActionButton disabled={busy || !inRange(next)} onClick={() => load(next)}>
          Weiter<ChevronRight size={16} aria-hidden="true" /></ActionButton>
      </div>
      {canPlan && <ActionButton disabled={busy} onClick={() => plan()}>Einsatz planen</ActionButton>}
      {access.dispatch && <ActionButton disabled={busy} onClick={() => {
        clear(); setView({ kind: 'route' });
      }}>Routenfolge prüfen</ActionButton>}
      <ActionButton disabled={busy} onClick={() => load(day, scale, company, true)}>
        <RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
    </div>
    <form className="board-tools" onSubmit={event => { event.preventDefault(); load(draft); }}>
      {picker}
      <label>Einsatzort<select value={branch} aria-disabled={busy}
        onChange={event => { if (!busy) setBranch(event.currentTarget.value); }}>
        <option value="">Alle erlaubten Orte</option>
        <option value="all">Ohne Ortsbindung</option>
        {page.branches.map(b => <option key={b.id} value={b.id}>{b.name}</option>)}
      </select></label>
      <label>Person oder Termin<input type="search" autoComplete="off" maxLength={120} list="board-titles"
        value={term} readOnly={busy} onChange={event => setTerm(event.currentTarget.value)} /></label>
      <datalist id="board-titles">{[...new Set(all.flatMap(s => [s.title, s.person]))]
        .map(t => <option key={t} value={t} />)}</datalist>
      <label>Datum<input type="date" min="2000-01-01" max="2199-12-31" required value={draft} readOnly={busy}
        onChange={event => setDraft(event.currentTarget.value)} /></label>
      <button className="craft-action" aria-disabled={busy}>Anzeigen</button>
    </form>
    <div className="record-tools">
      <strong role="status">{visible.length === 1 ? '1 Belegung' : visible.length + ' Belegungen'}</strong>
      {filtered && <ActionButton disabled={busy} onClick={() => { setBranch(''); setTerm(''); }}>Filter löschen</ActionButton>}
    </div>
    {!visible.length ? <EmptyState>{filtered ? 'Keine passenden Termine. Ändern Sie die Auswahl.' :
      'Für diesen Zeitraum sind keine Belegungen sichtbar.'}</EmptyState> :
      visible.some(s => s.entry.canEdit) &&
        <p className="board-hint">Termin zum Verschieben auswählen oder auf ein neues Ziel ziehen. Die Änderung wird vor dem Speichern angezeigt.</p>}
    <BoardGrid key={company + page.from + scale} from={page.from} days={page.days} scale={scale} slots={visible}
      busy={busy} plan={canPlan && scale === 'day' && page.days === 1 ? plan : undefined}
      openDay={value => load(value, 'day')} choose={(slot, target) => {
        if (!busy) { clear(); setView({ kind: 'move', slot, target }); }
      }} />
  </Panel>;
}
