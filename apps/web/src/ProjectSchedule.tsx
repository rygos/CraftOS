import { useState } from 'react';
import { ArrowLeft, CalendarClock, CalendarRange, ChartGantt, CheckCircle2, Circle, FileClock, Pencil, Plus } from 'lucide-react';
import { EmptyState, Panel, Tag } from './design';
import { Gantt } from './Gantt';
import type { FileControls, Person } from './projects';
import { RecordTable } from './RecordTable';
import { date, when } from './sales';
import { ScheduleEditor, type Editing } from './ScheduleEditor';
import { spanText, taskTypes, variance, type Scheduled } from './schedule';
import './schedule.css';

type Select = (item: Scheduled) => void;

function Deadlines({ rows, choose, busy }: { rows: Scheduled[]; choose: Select; busy: boolean }) {
  const deadlines = rows.filter(r => r.task.kind === 'milestone')
    .sort((a, b) => (b.varianceDays ?? -Infinity) - (a.varianceDays ?? -Infinity));
  if (!deadlines.length) return null;
  const missingDates = deadlines.filter(r => !r.contractDate).length;
  const late = deadlines.filter(r => !r.task.done && (r.varianceDays ?? 0) > 0).length;
  return <Panel titleId="project-deadlines" icon={CalendarClock} title="Vertragsfristen"
    caption={late === 1 ? 'Ein offener Meilenstein liegt hinter der Frist' :
      late > 1 ? late + ' offene Meilensteine liegen hinter der Frist' :
      missingDates > 0 ? 'Ohne Vertragsfrist lässt sich die Abweichung noch nicht berechnen.' :
      'Keine offenen Meilensteine mit Terminüberschreitung'}>
    <RecordTable entries={deadlines} rowKey={row => row.task.id} caption="Vertragstermin und Prognose" columns={[
      { label: 'Meilenstein', size: 'wide', render: row => <button className="record-link" disabled={busy}
        onClick={() => choose(row)}>{row.task.title}</button> },
      { label: 'Vertragsfrist', render: row => row.contractDate ? date(row.contractDate) : 'Nicht erfasst' },
      { label: 'Prognose', render: row => date(row.end) },
      { label: 'Abweichung', render: row => <Tag tone={row.varianceDays === null ? 'neutral' :
        row.varianceDays > 0 ? 'warning' : 'success'}>{variance(row.varianceDays)}</Tag> }
    ]} />
  </Panel>;
}

type DetailsProps = FileControls & {
  item: Scheduled; choose: Select; back: () => void; edit: (editor: Editing) => void; modify: () => void;
};

function Details({ record, busy, item, choose, back, edit, modify, actor, archived }: DetailsProps) {
  const { task } = item;
  const { schedule, rights, packages } = record;
  const work = packages.find(p => p.id === task.packageId)!;
  const site = rights.properties && record.sites.find(s => s.id === work.siteId);
  const order = rights.orders && work.orderId && record.orders.find(o => o.id === work.orderId);
  const phase = schedule.phases.find(p => p.id === task.phaseId);
  const prior = schedule.items.filter(row => task.predecessors.includes(row.task.id));
  const later = schedule.items.filter(row => row.task.predecessors.includes(task.id));
  const delays = schedule.delays.filter(row => row.taskId === task.id);
  const history = schedule.deadlines.filter(row => row.milestoneId === task.id);
  const pending = history.find(row => row.status === 'pending');
  const write = !record.siteId && !archived && !record.partial && !record.closed;
  const plan = write && rights.edit && !work.done;
  function links(title: string, rows: Scheduled[]) {
    return <div className="org-unit"><small>{title}</small>
      {!rows.length ? 'Keine in dieser Ansicht' : rows.map(row => <button className="craft-link" key={row.task.id}
        disabled={busy} onClick={() => choose(row)}>{row.task.title} · {spanText(row)}</button>)}</div>;
  }
  return <div className="crm-stack">
    <div><button className="craft-link" disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Zum Terminplan</button></div>
    <Panel title={task.title} titleId="schedule-item" icon={CalendarRange} focusOnOpen
      caption={taskTypes[task.kind] + ' · ' + phase?.title + ' · ' + work.title} actions={plan && <>
        <button className="craft-action" disabled={busy} onClick={modify}><Pencil size={16} aria-hidden="true" />Vorgang bearbeiten</button>
        {!task.done && <button className="craft-action" disabled={busy} onClick={() => edit({ kind: 'delay', item })}>
          Verzögerung erfassen</button>}</>}>
      <div className="project-strip">
        {site && <div className="org-unit"><small>Baustelle</small><strong>{site.name} · {site.number}</strong></div>}
        {order && <div className="org-unit"><small>Teilauftrag</small><strong>{order.number}</strong></div>}
        <div className="org-unit"><small>Verantwortlich</small><strong>{task.responsible.name}</strong></div>
        <div className="org-unit"><small>Frühester Beginn</small>{date(task.earliest)}</div>
        <div className="org-unit"><small>Prognose</small><strong>{spanText(item)}</strong></div>
        <div className="org-unit"><small>Bearbeitungsstand</small>
          <Tag tone={task.done ? 'success' : 'neutral'}>{task.done ? 'Erledigt' : 'Offen'}</Tag></div>
      </div>
      {(item.start < work.start || item.end > work.end) && <p className="schedule-hint">
        Die Prognose liegt außerhalb des Arbeitspakets vom {date(work.start)} bis {date(work.end)}. Prüfen Sie die Planung.</p>}
      <div className="project-strip">{links('Vorgänger', prior)}{links('Nachfolger', later)}</div>
    </Panel>
    {task.steps.length > 0 && <Panel titleId="schedule-steps" title="Prüfpunkte"
      caption={task.steps.filter(s => s.done).length + ' von ' + task.steps.length + ' erledigt'}>
      <ul>{task.steps.map((step, index) => {
        const Icon = step.done ? CheckCircle2 : Circle;
        return <li className="step-result" key={index}><Icon size={16} aria-hidden="true" />
          <span>{step.title}</span><Tag tone={step.done ? 'success' : 'neutral'}>{step.done ? 'Erledigt' : 'Offen'}</Tag></li>;
      })}</ul>
    </Panel>}
    {task.kind === 'milestone' && <Panel titleId="schedule-contract" title="Vertragsfrist" icon={FileClock}
      caption={item.contractDate ? date(item.contractDate) + ' · ' + variance(item.varianceDays) : 'Noch kein Vertragstermin erfasst'}
      actions={write && !task.done && rights.deadlines && !pending &&
        <button className="craft-action" disabled={busy} onClick={() => edit({ kind: 'deadline', item })}>
          {item.contractDate ? 'Friständerung vorschlagen' : 'Vertragsfrist festlegen'}</button>}>
      {history.length === 0 && <p>Die Vertragsfrist bleibt bei Änderungen der Prognose bestehen.</p>}
      <ol>{history.map(row => <li key={row.id} className="tenant-row">
        <div className="org-unit"><strong>{date(row.date)} · {row.reference}</strong>
          <span>{row.reason}</span><small>{when(row.requestedAt)} · {row.reviewedAt ?
            'Geprüft ' + when(row.reviewedAt) + ' · ' + row.note : row.status === 'pending' ?
              'Zweite Person erforderlich' : 'Erster Vertragstermin'}</small></div>
        <Tag tone={row.status === 'pending' ? 'warning' : row.status === 'approved' ? 'success' : 'neutral'}>
          {row.status === 'pending' ? 'In Prüfung' : row.status === 'approved' ? 'Bestätigt' : 'Abgelehnt'}</Tag>
        {row.status === 'pending' && write && rights.reviewDeadlines && row.actorId !== actor &&
          <button className="craft-action" disabled={busy} onClick={() => edit({ kind: 'review', item, request: row })}>
            Friständerung prüfen</button>}
      </li>)}</ol>
    </Panel>}
    {delays.length > 0 && <Panel titleId="schedule-delays" title="Verzögerungen" icon={CalendarClock}
      caption={'Zusätzlich ' + item.delayDays + (item.delayDays === 1 ? ' Tag' : ' Tage') + ' an diesem Vorgang'}>
      <ol>{delays.map((entry, index) => <li key={index} className="tenant-row">
        <div className="org-unit"><strong>{date(entry.on)} · {entry.cause}</strong>
          <span>Ende zuvor {date(entry.before)} · danach {date(entry.after)}</span>
          <small>Erfasst {when(entry.recordedAt)}</small></div>
        <Tag tone="warning">+{entry.days} {entry.days === 1 ? 'Tag' : 'Tage'}</Tag>
      </li>)}</ol>
    </Panel>}
  </div>;
}

export function ProjectSchedule(props: FileControls) {
  const { record, actor, archived, api, path, busy, clear, run } = props;
  const { schedule, rights } = record;
  const [editor, edit] = useState<Editing>();
  const [selected, inspect] = useState<string>();
  const selectedItem = schedule.items.find(row => row.task.id === selected);
  const canEdit = rights.edit && !archived && !record.siteId && !record.closed && !record.partial;
  const ready = record.packages.some(p => !p.done);
  const add = canEdit && ready && schedule.phases.length > 0;
  const choose = (row: Scheduled) => { clear(); inspect(row.task.id); };
  function task(item?: Scheduled, phaseId?: string) {
    void run(async () => edit({ kind: 'task', item, phaseId, people: await api<Person[]>(path + '/people') }),
      'Personen geladen.');
  }
  if (editor) return <ScheduleEditor {...props} editor={editor} cancel={() => edit(undefined)} />;
  if (selectedItem) return <Details {...props} item={selectedItem} key={selectedItem.task.id} choose={choose}
    edit={edit} back={() => { clear(); inspect(undefined); }} modify={() => task(selectedItem)} />;
  const completed = schedule.items.filter(row => row.task.done).length;
  const summary = schedule.items.length === 0 ? 'Noch keine Vorgänge' :
    schedule.items.length === 1 ? (completed ? 'Ein Vorgang erledigt' : 'Ein offener Vorgang') :
    completed + ' von ' + schedule.items.length + ' Vorgängen erledigt';
  const reviews = schedule.deadlines.filter(d => d.status === 'pending');
  return <div className="crm-stack">
    <Panel title="Terminplan" titleId="project-schedule-plan" icon={ChartGantt} focusOnOpen
      caption={(schedule.phases.length === 1 ? '1 Phase' : schedule.phases.length + ' Phasen') + ' · ' + summary}
      actions={canEdit && <>
        <button className="craft-action" disabled={busy} onClick={() => edit({ kind: 'phase' })}>
          <Plus size={16} aria-hidden="true" />Phase anlegen</button>
        {add && <button className="craft-action primary" disabled={busy} onClick={() => task()}>
          <Plus size={16} aria-hidden="true" />Vorgang planen</button>}
      </>}>
      {schedule.items.length ? <Gantt schedule={schedule} busy={busy} choose={choose} /> :
        <EmptyState>{!canEdit ? 'Keine Vorgänge in dieser Ansicht.' : !ready ?
          'Planen Sie zuerst ein offenes Arbeitspaket unter „Planung“.' : schedule.phases.length ?
            'Planen Sie jetzt eine Aufgabe, eine Checkliste oder einen Meilenstein.' :
            'Legen Sie Ihre erste Phase an, zum Beispiel die Rohinstallation.'}</EmptyState>}
    </Panel>
    {reviews.length > 0 && <Panel titleId="schedule-reviews" title="Offene Friständerungen" icon={FileClock}>
      <ul>{reviews.map(request => {
        const item = schedule.items.find(row => row.task.id === request.milestoneId)!;
        return <li className="tenant-row" key={request.id}>
          <button className="record-link" disabled={busy} onClick={() => choose(item)}>{item.task.title}</button>
          <span>{date(item.contractDate!)} → {date(request.date)}</span>
          {rights.reviewDeadlines && !record.siteId && !record.partial && !record.closed && !archived && request.actorId !== actor ?
            <button className="craft-action" disabled={busy} onClick={() => edit({ kind: 'review', item, request })}>
              Friständerung prüfen</button> : <Tag tone="warning">In Prüfung</Tag>}
        </li>;
      })}</ul>
    </Panel>}
    <Deadlines rows={schedule.items} busy={busy} choose={choose} />
    {schedule.phases.map(phase => {
      const tasks = schedule.items.filter(row => row.task.phaseId === phase.id);
      return <Panel titleId={'phase-' + phase.id} title={phase.title} key={phase.id} actions={canEdit && <>
        <button className="craft-link" disabled={busy} aria-label={'Umbenennen ' + phase.title}
          onClick={() => edit({ kind: 'phase', phase })}>Umbenennen</button>
        {add && <button className="craft-link" disabled={busy} aria-label={'Vorgang hinzufügen in ' + phase.title}
          onClick={() => task(undefined, phase.id)}>Vorgang hinzufügen</button>}
      </>}>
        {!tasks.length ? <p>In dieser Phase sind noch keine Vorgänge geplant.</p> :
          <RecordTable entries={tasks} rowKey={row => row.task.id} caption={'Vorgänge · ' + phase.title} columns={[
            { label: 'Vorgang', size: 'wide', render: row => <div className="org-unit">
              <button className="record-link" onClick={() => choose(row)} disabled={busy}>{row.task.title}</button>
              <small>{taskTypes[row.task.kind]} · {row.task.responsible.name}</small></div> },
            { label: 'Zeitraum', render: row => <div className="org-unit">{spanText(row)}
              {row.delayDays > 0 && <Tag tone="warning">+{row.delayDays} {row.delayDays === 1 ? 'Tag' : 'Tage'}</Tag>}</div> },
            { label: 'Vorgänger', render: row => schedule.items.filter(r => row.task.predecessors.includes(r.task.id))
              .map(r => r.task.title).join(', ') || '–' },
            { label: 'Stand', size: 'short', render: row => row.task.done ? <Tag tone="success">Erledigt</Tag> :
              <Tag>{row.task.steps.length ? row.task.steps.filter(s => s.done).length + ' / ' + row.task.steps.length : 'Offen'}</Tag> }
          ]} />}
      </Panel>;
    })}
  </div>;
}
