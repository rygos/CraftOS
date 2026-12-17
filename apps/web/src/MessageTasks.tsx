import { useState } from 'react';
import { ArrowLeft, CheckCheck, ClipboardCheck, FileText, Plus } from 'lucide-react';
import { EmptyState, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { actorLabel, type Person } from './projects';
import { date, field, pathFor, today, when, type InternalTask, type Page, type SalesProps } from './sales';

export function AssignMessage({ message, busy, run, source }: Pick<SalesProps, 'busy' | 'source' | 'run'> & {
  message: string;
}) {
  const [form, open] = useState<{ people: Person[]; requestId: string }>();
  const [created, save] = useState<InternalTask>();
  if (created) return <Panel titleId="created-assignment" title="Aufgabe angelegt" icon={ClipboardCheck} focusOnOpen>
    <strong>{created.title}</strong><p>{created.responsible.name} · Fällig am {date(created.due)}</p>
    <p>Unter „Interne Aufgaben“ finden Sie die Aufgaben für diesen Kunden.</p>
    <button className="craft-action" disabled={busy} onClick={() => save(undefined)}>Weitere Aufgabe vorbereiten</button>
  </Panel>;
  return <Panel titleId="assign-message" title="Interne Aufgabe" icon={ClipboardCheck}>
    {!form ? <>
      <p>Termin und Zuständigkeit festlegen. Der Zugriff auf die Nachricht bleibt getrennt.</p>
      <button className="craft-action" disabled={busy} onClick={() => void run(async () =>
        open({ people: await source<Person[]>(message + '/assignees'), requestId: crypto.randomUUID() }),
      'Personen geladen.')}><Plus size={16} aria-hidden="true" />Aufgabe aus Nachricht</button>
    </> : <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      void run(async () => {
        save(await source<InternalTask>(message + '/tasks', 'POST', { requestId: form.requestId,
          title: field(data, 'title'), responsibleId: field(data, 'person'), due: field(data, 'due') }));
        open(undefined);
      }, 'Interne Aufgabe angelegt.');
    }}>
      <label>Aufgabentitel<input name="title" maxLength={160} required aria-describedby="assignment-scope" /></label>
      <p id="assignment-scope">Verwenden Sie einen eigenständigen Titel. Die zuständige Person sieht ihn auch ohne Nachrichtenrecht.</p>
      <label>Zuständig<select name="person" required defaultValue="">
        <option value="" disabled>Person auswählen</option>
        {form.people.map(p => <option key={p.userId} value={p.userId}>{actorLabel(form.people, p)}</option>)}
      </select></label>
      <label>Fällig am<input type="date" name="due" required /></label>
      <div className="org-actions"><button className="craft-action primary" disabled={busy}>Aufgabe anlegen</button>
        <button type="button" className="craft-action" disabled={busy} onClick={() => open(undefined)}>Abbrechen</button></div>
    </form>}
  </Panel>;
}

type Original = { message: { subject: string; private: boolean }; body: string };

export function InternalTasks({ first, busy, customer, run, source }: SalesProps & { first: Page<InternalTask> }) {
  const [completed, change] = useState(false);
  const [page, show] = useState(first);
  const [original, inspect] = useState<Original>();
  const base = '/communication' + pathFor(customer.id);
  const path = base + '/tasks';
  function load(done: boolean, after?: string) {
    void run(async () => {
      const result = await source<Page<InternalTask>>(path + '?completed=' + done + (after ? '&after=' + after : ''));
      show(after ? { ...result, items: page.items.concat(result.items) } : result);
      change(done);
    }, 'Interne Aufgaben geladen.');
  }
  if (original) return <Panel icon={FileText} titleId="task-source" title={original.message.subject} focusOnOpen
    caption={original.message.private ? 'Private Nachricht' : 'Nachricht'}>
    <p className="sales-text">{original.body}</p>
    <button className="craft-link" disabled={busy} onClick={() => inspect(undefined)}>
      <ArrowLeft size={16} aria-hidden="true" />Zu den internen Aufgaben</button>
  </Panel>;
  return <Panel icon={ClipboardCheck} titleId="internal-tasks" title="Interne Aufgaben"
    caption="Von Ihnen oder für Sie angelegt · nach Fälligkeit"
    actions={[false, true].map(done => <button key={String(done)} type="button" className="craft-action"
      aria-pressed={done === completed} disabled={busy} onClick={() => load(done)}>{done ? 'Erledigt' : 'Offen'}</button>)}>
    {!page.items.length ? <EmptyState>{completed ? 'Keine erledigten Aufgaben.' : 'Keine offenen Aufgaben.'}</EmptyState> :
      <RecordTable entries={page.items} rowKey={row => row.id} caption="Interne Aufgaben dieses Kunden" columns={[
        { label: 'Aufgabe', size: 'wide', render: row => <div className="org-unit"><strong>{row.title}</strong>
          {row.messageId && <button className="craft-link" disabled={busy} aria-label={'Originalnachricht zu ' + row.title}
            onClick={() => void run(async () => inspect(await source<Original>(base + '/messages/' + row.messageId)),
              'Originalnachricht geladen.')}>Originalnachricht</button>}</div> },
        { label: 'Zuständig', render: row => row.responsible.name },
        { label: 'Fällig am', render: row => <div className="org-unit">{date(row.due)}
          {!row.completedAt && row.due < today() && <Tag tone="warning">Überfällig</Tag>}</div> },
        { label: 'Stand', render: row => row.completedAt ? <div className="org-unit"><Tag tone="success">Erledigt</Tag>
          <small>{when(row.completedAt)}</small></div> : !customer.archived && row.canFinish ?
          <button className="craft-action" disabled={busy} aria-label={'Erledigen ' + row.title} onClick={() => void run(async () => {
            await source(path + '/' + row.id + '/completion', 'POST', {});
            show(await source<Page<InternalTask>>(path));
          }, 'Aufgabe erledigt.')}><CheckCheck size={16} aria-hidden="true" />Erledigen</button> : <Tag>Offen</Tag> }
      ]} />}
    {page.next && <button className="craft-action" disabled={busy} onClick={() => load(completed, page.next!)}>Weitere Aufgaben</button>}
  </Panel>;
}
