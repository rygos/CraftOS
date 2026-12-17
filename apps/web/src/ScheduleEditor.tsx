import { useState } from 'react';
import { CalendarClock, CalendarRange, ClipboardCheck, FileCheck2, ListChecks, Plus, X } from 'lucide-react';
import { Panel } from './design';
import { actorLabel, type FileControls, type Person } from './projects';
import { date, field, today } from './sales';
import { forbiddenLinks, spanText, taskTypes, type Deadline, type Phase, type Scheduled, type TaskType } from './schedule';

export type Editing = { kind: 'phase'; phase?: Phase }
  | { kind: 'task'; people: Person[]; item?: Scheduled; phaseId?: string }
  | { kind: 'delay' | 'deadline'; item: Scheduled }
  | { kind: 'review'; item: Scheduled; request: Deadline };

type Props = FileControls & { editor: Editing; cancel: () => void };

function Controls({ busy, cancel, title, disabled }: Pick<Props, 'busy' | 'cancel'> & { title: string; disabled?: boolean }) {
  return <div className="org-actions"><button type="submit" className="craft-action primary" disabled={busy || disabled}>{title}</button>
    <button className="craft-action" type="button" disabled={busy} onClick={cancel}>Abbrechen</button></div>;
}

function TaskEditor({ record, busy, change, cancel, editor }: Props & { editor: Extract<Editing, { kind: 'task' }> }) {
  const { people, item } = editor;
  const current = item?.task;
  const { phases, items } = record.schedule;
  const available = record.packages.filter(p => !p.done);
  const omit = forbiddenLinks(items, current?.id ?? '');
  const options = items.filter(row => !omit.has(row.task.id));
  const [kind, type] = useState<TaskType>(current?.kind ?? 'task');
  const [packageId, select] = useState(current?.packageId ?? (available.length === 1 ? available[0].id : ''));
  const [steps, setSteps] = useState(() => (current?.steps ?? []).map((s, key) => ({ ...s, key })));
  const [before, requireTasks] = useState(current?.predecessors ?? []);
  const [first, start] = useState(current?.earliest ?? available.find(p => p.id === packageId)?.start ?? '');
  const [done, finish] = useState(current?.done ?? false);
  const [waiting, pending] = [options.some(row => before.includes(row.task.id) && !row.task.done),
    record.schedule.deadlines.some(d => d.milestoneId === current?.id && d.status === 'pending')];
  const noSteps = kind === 'checklist' && !steps.length;
  const ready = kind === 'milestone' || !steps.some(step => !step.done);
  const blocked = done && (waiting || pending || !ready || current?.done);
  const active = available.find(p => p.id === packageId);
  return <Panel titleId="task-editor" title={current ? 'Vorgang bearbeiten' : 'Vorgang planen'} icon={ListChecks} focusOnOpen>
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      if (blocked || noSteps) return;
      const data = new FormData(event.currentTarget);
      change({ task: { id: current?.id, phaseId: field(data, 'phase'), packageId, kind, title: field(data, 'title'),
        responsibleId: field(data, 'person'), earliest: first, days: kind === 'milestone' ? 1 : Number(field(data, 'days')),
        predecessors: before, steps: kind === 'milestone' ? [] : steps.map(({ title, done }) => ({ title, done })), done } },
      'Vorgang und abhängige Termine gespeichert.', cancel);
    }}>
      <div className="crm-fields">
        <label>Vorgangsart<select value={kind} disabled={!!current}
          onChange={event => type(event.target.value as TaskType)}>
          {Object.entries(taskTypes).map(([k, label]) => <option value={k} key={k}>{label}</option>)}
        </select></label>
        <label>Bezeichnung<input name="title" required maxLength={160} defaultValue={current?.title} /></label>
        <label>Projektphase<select name="phase" required defaultValue={current?.phaseId ?? editor.phaseId ?? phases[0].id}>
          {phases.map(p => <option key={p.id} value={p.id}>{p.title}</option>)}
        </select></label>
        <label>Arbeitspaket<select required disabled={!!current} value={packageId} onChange={event => {
          select(event.target.value);
          if (!first) start(available.find(p => p.id === event.target.value)?.start ?? '');
        }}>
          <option value="" disabled>Arbeitspaket wählen</option>
          {available.map(p => <option key={p.id} value={p.id}>{p.title} · {record.sites.find(s => s.id === p.siteId)?.name}</option>)}
        </select></label>
        <label>Verantwortlich<select name="person" required
          defaultValue={people.find(p => p.userId === current?.responsible.userId)?.userId ?? ''}>
          <option value="" disabled>Person auswählen</option>
          {people.map(p => <option key={p.userId} value={p.userId}>{actorLabel(people, p)}</option>)}
        </select></label>
        <label>Frühester Beginn<input type="date" required value={first} onChange={event => start(event.target.value)} /></label>
        {kind !== 'milestone' && <label>Dauer in Kalendertagen<input type="number" min={1} required name="days"
          defaultValue={current?.days ?? 1} /></label>}
      </div>
      {active && <p>Zeitraum des Arbeitspakets · {date(active.start)} – {date(active.end)}</p>}
      {options.length > 0 && <fieldset className="schedule-box">
        <legend>Vorgänger</legend>
        <p>Dieser Vorgang beginnt frühestens am Tag nach dem letzten Vorgänger. Abhängige Termine werden neu berechnet.</p>
        {options.map(({ task, end }) => <label key={task.id} className="quote-check">
          <input type="checkbox" checked={before.includes(task.id)}
            onChange={event => requireTasks(event.target.checked ? [...before, task.id] : before.filter(id => id !== task.id))} />
          <span>{task.title} · bis {date(end)}</span></label>)}
      </fieldset>}
      {kind !== 'milestone' && <fieldset className="schedule-box">
        <legend>Prüfpunkte</legend>
        {steps.map((step, index) => <div className="step-editor" key={step.key}>
          <label className="quote-check"><input type="checkbox" aria-label={'Prüfpunkt ' + (index + 1) + ' erledigt'}
            checked={step.done} onChange={event => setSteps(steps.map(s => s === step ? { ...s, done: event.target.checked } : s))} />
          </label>
          <input aria-label={'Prüfpunkt ' + (index + 1)} required maxLength={160} value={step.title}
            onChange={event => setSteps(steps.map(s => s === step ? { ...s, title: event.target.value } : s))} />
          <button type="button" className="icon-action" aria-label={'Prüfpunkt ' + (index + 1) + ' entfernen'}
            onClick={() => setSteps(steps.filter(s => s !== step))}><X size={16} aria-hidden="true" /></button>
        </div>)}
        <button type="button" className="craft-action" onClick={() => setSteps([...steps,
          { key: (steps.at(-1)?.key ?? -1) + 1, title: '', done: false }])}><Plus size={16} aria-hidden="true" />Prüfpunkt hinzufügen</button>
        {noSteps && <p>Eine Checkliste braucht mindestens einen Prüfpunkt.</p>}
      </fieldset>}
      {!!item?.delayDays && <p>Die Planung berücksichtigt zusätzlich {item.delayDays}
        {item.delayDays === 1 ? ' Tag' : ' Tage'} erfasste Verzögerung.</p>}
      <label className="quote-check"><input type="checkbox" checked={done}
        onChange={event => finish(event.target.checked)} />Vorgang erledigt</label>
      {blocked && <p role="status">{current?.done ? 'Entfernen Sie die Erledigung, um den Vorgang wieder zu öffnen.' :
        'Erledigen Sie zuerst alle Vorgänger und Prüfpunkte und klären Sie offene Friständerungen.'}</p>}
      <Controls busy={busy} cancel={cancel} title="Vorgang speichern" disabled={blocked || noSteps} />
    </form>
  </Panel>;
}

export function ScheduleEditor(props: Props) {
  const { editor, busy, change, cancel } = props;
  if (editor.kind === 'task') return <TaskEditor {...props} editor={editor} />;
  if (editor.kind === 'phase') return <Panel titleId="phase-editor" icon={CalendarRange} focusOnOpen
    title={editor.phase ? 'Phase umbenennen' : 'Phase anlegen'}>
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      change({ phase: { id: editor.phase?.id, title: field(new FormData(event.currentTarget), 'title') } },
        'Phase gespeichert.', cancel);
    }}>
      <label>Phasenname<input name="title" required maxLength={120} defaultValue={editor.phase?.title} /></label>
      <Controls busy={busy} cancel={cancel} title="Phase speichern" />
    </form>
  </Panel>;
  const { item } = editor;
  if (editor.kind === 'delay') return <Panel titleId="delay-editor" icon={CalendarClock} title="Verzögerung erfassen"
    caption={item.task.title + ' · ' + spanText(item)} focusOnOpen>
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      change({ delay: { taskId: item.task.id, cause: field(data, 'cause'), on: field(data, 'on'),
        days: Number(field(data, 'days')) } }, 'Verzögerung und neue Prognose gespeichert.', cancel);
    }}>
      <div className="crm-fields">
        <label>Festgestellt am<input type="date" name="on" required defaultValue={today()} /></label>
        <label>Zusätzliche Kalendertage<input type="number" name="days" required min={1} /></label>
      </div>
      <label>Ursache<input name="cause" required maxLength={500} /></label>
      <p>Die Prognose wird um diese Tage verschoben. Abhängige Vorgänge folgen, Vertragsfristen bleiben bestehen.
        Der Eintrag bleibt in der Zeitfolge erhalten.</p>
      <Controls busy={busy} cancel={cancel} title="Verzögerung speichern" />
    </form>
  </Panel>;
  if (editor.kind === 'review') return <Panel titleId="deadline-decision" title="Friständerung prüfen"
    caption={item.task.title} icon={ClipboardCheck} focusOnOpen>
    <p>Bisher {date(item.contractDate!)} · beantragt {date(editor.request.date)} · Prognose {date(item.end)}</p>
    <p>{editor.request.reference} · {editor.request.reason}</p>
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      change({ reviewDeadline: { requestId: editor.request.id, approved: field(data, 'decision') === 'yes', note: field(data, 'note') } },
        'Entscheidung zur Vertragsfrist gespeichert.', cancel);
    }}>
      <label>Entscheidung<select defaultValue="" required name="decision">
        <option value="" disabled>Entscheidung wählen</option>
        <option value="yes">Änderung freigeben</option><option value="no">Änderung ablehnen</option>
      </select></label>
      <label>Prüfvermerk<input name="note" maxLength={500} required /></label>
      <Controls busy={busy} cancel={cancel} title="Entscheidung speichern" />
    </form>
  </Panel>;
  return <Panel titleId="deadline-editor" title={item.contractDate ? 'Friständerung vorschlagen' : 'Vertragsfrist festlegen'}
    icon={FileCheck2} caption={item.task.title + ' · Prognose ' + date(item.end)} focusOnOpen>
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      change({ deadline: { milestoneId: item.task.id, date: field(data, 'due'), reference: field(data, 'reference'),
        reason: field(data, 'reason') } }, item.contractDate ? 'Friständerung zur Prüfung vorgelegt.' : 'Vertragsfrist gespeichert.', cancel);
    }}>
      {item.contractDate && <p>Bisher {date(item.contractDate)}. Eine zweite berechtigte Person muss der Änderung zustimmen.</p>}
      <div className="crm-fields">
        <label>Vertragstermin<input type="date" name="due" required defaultValue={item.contractDate ?? item.end} /></label>
        <label>Vertrag oder Nachtrag<input name="reference" maxLength={160} required /></label>
      </div>
      <label>Begründung<input name="reason" maxLength={500} required /></label>
      <Controls busy={busy} cancel={cancel} title={item.contractDate ? 'Änderung vorlegen' : 'Vertragsfrist speichern'} />
    </form>
  </Panel>;
}
