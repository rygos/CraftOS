import { useId, useLayoutEffect, useRef, useState } from 'react';
import { ActionButton } from './design';
import type { ProjectFile, ProjectIndex } from './projects';
import { booked, checkReceipt, choices, command, directory, directoryPath, employeeLabel, filePath,
  previewPath, verified, type Booking, type Candidate, type Choice, type DispatchContext,
  type Preview, type Project } from './dispatchSelection';

export type BookingSession = {
  tenantId: string; actorId: string; companyId: string;
  generation: number; expiresAt: number; signal: AbortSignal; current: () => boolean;
  api: <T>(path: string, method?: string, body?: object, signal?: AbortSignal, sent?: () => void) => Promise<T>;
};
type Props = { context: DispatchContext; session: BookingSession; busy: boolean; unconfirmed: () => void };
type Selection = { project: Project; task: Choice; preview: Preview };
type Step = { kind: 'start' } | { kind: 'projects'; items: Project[]; next: string | null }
  | { kind: 'tasks'; project: Project; items: Choice[] }
  | ({ kind: 'people'; changed: boolean } & Selection)
  | ({ kind: 'confirm'; selected: Candidate; changed: boolean } & Selection)
  | { kind: 'stop'; message: string; denied: boolean }
  | { kind: 'done'; message: string; project: Project; task: Choice };

const verbs = { none: 'Freigeben', withdrawn: 'Erneut freigeben', current: 'Freigabe entziehen',
  'replacement-required': 'Zuordnung ersetzen' };
const states = { none: 'Noch nicht zugeordnet', withdrawn: 'Entzogen', current: 'Bereits freigegeben',
  'replacement-required': 'Andere Zuordnung aktiv' };

export function BookedDispatch(props: Props) {
  const { context, session } = props;
  const booking = booked(context);
  const until = Math.min(session.expiresAt, Date.parse(context.outcome.entry.endUtc));
  if (!booking || context.tenantId !== session.tenantId || context.actorId !== session.actorId ||
      context.companyId !== session.companyId || !Number.isSafeInteger(session.generation) || !Number.isFinite(until) ||
      !session.current() || session.signal.aborted || Date.now() >= until) return null;
  const key = [context.tenantId, context.actorId, context.companyId, session.generation, until,
    booking.appointmentId, booking.allocationRevision, booking.branchId, booking.lead, booking.teamId].join(':');
  return <DispatchSteps key={key} {...props} booking={booking} until={until} />;
}

function DispatchSteps({ context, session, busy, booking, until, unconfirmed }: Props & { booking: Booking; until: number }) {
  const [step, setStep] = useState<Step>({ kind: 'start' });
  const [pending, setPending] = useState('');
  const [expired, setExpired] = useState(false);
  const flight = useRef<AbortController | null>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  const id = useId();
  const company = context.companyId;
  const label = (person: Candidate) => {
    const name = employeeLabel(context.page, booking, person);
    if (step.kind !== 'people' && step.kind !== 'confirm') return name;
    return step.preview.candidates.some(other => other !== person &&
      employeeLabel(context.page, booking, other) === name) ? name + ' · ' + person.employeeId : name;
  };
  const active = () => !expired && !session.signal.aborted && session.current() && Date.now() < until;
  const disabled = busy || !!pending;

  useLayoutEffect(() => {
    function expire() {
      flight.current?.abort();
      setStep({ kind: 'start' });
      setExpired(true);
    }
    const timer = window.setTimeout(expire, Math.max(0, until - Date.now()));
    session.signal.addEventListener('abort', expire, { once: true });
    return () => {
      session.signal.removeEventListener('abort', expire);
      window.clearTimeout(timer);
      flight.current?.abort();
    };
  }, [session.signal, until]);

  useLayoutEffect(() => {
    if (step.kind !== 'start' && step.kind !== 'confirm') heading.current?.focus();
  }, [step.kind]);

  async function run(activity: string, work: (signal: AbortSignal,
    attempt: { sent: () => void; rejected: () => void }) => Promise<Step>) {
    if (disabled || flight.current || !active()) return;
    const controller = new AbortController();
    flight.current = controller;
    const signal = controller.signal;
    // This controller identifies only this attempt. An abort cannot undo a submitted POST.
    let submitted = false;
    function uncertain() {
      if (!submitted || flight.current !== controller) return;
      submitted = false;
      unconfirmed();
    }
    signal.addEventListener('abort', uncertain, { once: true });
    setPending(activity);
    try {
      const next = await work(signal, {
        sent: () => { submitted = true; },
        rejected: () => { submitted = false; }
      });
      if (!signal.aborted && active()) {
        submitted = false;
        setStep(next);
      }
    } catch (reason) {
      if (signal.aborted || !active()) return;
      const denied = reason === 401 || reason === 403 || reason === 404;
      if (denied) submitted = false;
      if (submitted) {
        setStep({ kind: 'start' });
        return;
      }
      const message = reason === 401 ? 'Sitzung abgelaufen. Bitte erneut anmelden.'
        : reason === 403 ? 'Für diese Zuordnung fehlt die Berechtigung.'
        : reason === 404 ? 'Der Einsatz oder die Aufgabe ist nicht mehr verfügbar.'
        : reason === 409 ? 'Der Stand hat sich geändert. Bitte Buchung und Projekt neu prüfen.'
        : 'Der Stand konnte nicht sicher geprüft werden.';
      setStep({ kind: 'stop', message, denied });
    } finally {
      signal.removeEventListener('abort', uncertain);
      uncertain();
      if (!signal.aborted) {
        flight.current = null;
        setPending('');
      }
    }
  }

  function projects(after?: string) {
    void run('Projekte werden geladen …', async signal => {
      const index = await session.api<ProjectIndex>(directoryPath(company, after), 'GET', undefined, signal);
      return { kind: 'projects', ...directory(index, company, after) };
    });
  }

  function tasks(project: Project) {
    void run('Aufgaben werden geladen …', async signal => {
      const record = await session.api<ProjectFile>(filePath(project), 'GET', undefined, signal);
      return { kind: 'tasks', project, items: choices(record, company, project) };
    });
  }

  async function inspect(project: Project, task: Choice, signal: AbortSignal, changed = false): Promise<Extract<Step, { kind: 'people' }>> {
    if (signal.aborted || !active()) throw 401;
    const result = await session.api<unknown>(previewPath(company, booking, project, task), 'GET', undefined, signal);
    return { kind: 'people', project, task, preview: verified(result, booking, project, task), changed };
  }

  function confirm() {
    if (step.kind !== 'confirm') return;
    const { project, task, preview, selected } = step;
    void run('Zuordnung wird geprüft …', async (signal, attempt) => {
      // A previous selection never authorizes a changed account, booking or stream head.
      const fresh = await inspect(project, task, signal, true);
      if (signal.aborted || !active()) throw 401;
      const current = fresh.preview.candidates.find(c => c.employeeId === selected.employeeId);
      if (!current || fresh.preview.teamId !== preview.teamId || current.userId !== selected.userId ||
          current.headRevision !== selected.headRevision || current.headState !== selected.headState) return fresh;
      const { path, body } = command(company, booking, project, task, fresh.preview, current);
      try {
        const result = await session.api<unknown>(path, 'POST', body, signal, attempt.sent);
        checkReceipt(result, body);
      } catch (reason) {
        if (reason !== 409) throw reason;
        attempt.rejected();
        return inspect(project, task, signal, true);
      }
      return { kind: 'done', project, task, message: label(selected) + (body.withdraw
        ? ' · Serverfreigabe entzogen.' : ' · Serverfreigabe bestätigt.') };
    });
  }

  if (!active()) return null;
  return <section aria-labelledby={id} className="org-unit" style={{ overflowWrap: 'anywhere' }}>
    <h3 ref={heading} tabIndex={-1} id={id}>Mobiler Auftrag</h3>
    <div role="status" aria-live="polite">{pending || (step.kind === 'done' ? step.message : '')}</div>
    {step.kind === 'start' && <>
      <p>Die Berechtigung wird für die gewählte Aufgabe geprüft.</p>
      <div><ActionButton disabled={disabled} onClick={() => projects()}>Zuordnung prüfen</ActionButton></div>
    </>}
    {step.kind === 'projects' && <>
      <strong>Kunde und Projekt wählen</strong>
      {!step.items.length && <p>Keine offenen Projekte auf dieser Seite.</p>}
      {step.items.map(p => <div key={p.id}><ActionButton disabled={disabled} onClick={() => tasks(p)}>
        {p.customer} · {p.number} · {p.name}</ActionButton></div>)}
      {step.next && <div><ActionButton disabled={disabled} onClick={() => projects(step.next!)}>
        Weitere Projekte</ActionButton></div>}
    </>}
    {step.kind === 'tasks' && <>
      <strong>{step.project.customer} · {step.project.number} · {step.project.name}</strong>
      <span>Offene Aufgabe wählen</span>
      {!step.items.length && <p>Keine offene Aufgabe mit Auftragsbezug.</p>}
      {step.items.map(task => <div key={task.taskId}><ActionButton disabled={disabled}
        onClick={() => void run('Berechtigung wird geprüft …', signal => inspect(step.project, task, signal))}>
        {task.label}
      </ActionButton></div>)}
    </>}
    {(step.kind === 'people' || step.kind === 'confirm') && <>
      <strong>{step.project.customer} · {step.project.number} · {step.project.name}</strong>
      <span>{step.task.label}</span>
    </>}
    {(step.kind === 'people' || step.kind === 'confirm') && <>
      {step.changed && <p role="alert">Stand geändert. Bitte prüfen Sie die neue Auswahl und bestätigen Sie erneut.</p>}
      {!step.preview.candidates.length ? <p>Für diese Aufgabe ist keine gebuchte Person verfügbar.</p> :
        <fieldset disabled={disabled} style={{ minInlineSize: 0 }}>
          <legend>Eine gebuchte Person wählen</legend>
          {step.preview.candidates.map(person => <div key={person.employeeId}><label>
            <input type="radio" name={id} checked={step.kind === 'confirm' && step.selected === person}
              onChange={() => { if (active()) setStep({ ...step, kind: 'confirm', selected: person }); }} />
            {label(person)} · {states[person.headState]}
          </label></div>)}
        </fieldset>}
    </>}
    {step.kind === 'confirm' && <>
      <strong>{label(step.selected)}</strong>
      <p>{step.selected.headState === 'current' ? 'Die Person verliert die Freigabe für diesen Einsatz.'
        : step.selected.headState === 'replacement-required' ? 'Die bisherige Zuordnung dieser Person wird ersetzt.'
        : 'Nur diese Person erhält die Freigabe.'}</p>
      <div className="org-actions">
        <ActionButton disabled={disabled} onClick={confirm}>{verbs[step.selected.headState]}</ActionButton>
        <ActionButton disabled={disabled} onClick={() => setStep({ kind: 'start' })}>Abbrechen</ActionButton>
      </div>
    </>}
    {step.kind === 'done' && <div><ActionButton disabled={disabled}
      onClick={() => void run('Stand wird geprüft …', signal => inspect(step.project, step.task, signal))}>
      Stand erneut prüfen</ActionButton></div>}
    {step.kind === 'stop' && <p role="alert">{step.message}</p>}
    {(step.kind === 'tasks' || step.kind === 'people' || step.kind === 'done' || (step.kind === 'stop' && !step.denied)) &&
      <div><ActionButton disabled={disabled} onClick={() => projects()}>Projekte neu laden</ActionButton></div>}
  </section>;
}
