import { useState } from 'react';
import { BadgeCheck, Camera, CircleCheckBig, ClipboardList, Hammer, History, UserRound } from 'lucide-react';
import { Panel, Tag } from './design';
import type { DocumentPage } from './documents';
import { AttachedPhoto, PhotoPicker, photoPath } from './InspectionPhotos';
import { actions, handoverName, isLate, partName, statuses, type Defect, type Handover, type InspectionControls,
  type Part, type Photo } from './inspections';
import { actorLabel, type Person } from './projects';
import { date, field, when } from './sales';

export function DefectTag({ item, day }: { item: Defect; day: string }) {
  const late = isLate(item, day);
  return <Tag tone={late ? 'danger' : item.state === 'closed' ? 'success' : item.state === 'reported' ? 'warning' : 'neutral'}>
    {late ? 'Überfällig' : statuses[item.state]}
  </Tag>;
}

function Assignment({ team, due, min, user }: { team: Person[]; due?: string; min: string; user?: string }) {
  return <div className="crm-fields">
    <label>Verantwortlich<select name="person" required defaultValue={team.some(p => p.userId === user) ? user : ''}>
      <option value="">Person wählen</option>
      {team.map(person => <option value={person.userId} key={person.userId}>{actorLabel(team, person)}</option>)}
    </select></label>
    <label>Beheben bis<input type="date" name="due" required min={min} defaultValue={due && due >= min ? due : ''} /></label>
  </div>;
}

export type Opening = { part: Part; protocol: Handover; page: DocumentPage; team: Person[] };

export function DefectForm({ opening, back, show, ...controls }: InspectionControls & {
  opening: Opening; back: () => void; show: (id: string) => void;
}) {
  const { part, protocol, page, team } = opening;
  const { record, busy, save, log } = controls;
  const [photo, select] = useState<Photo | null>(null);
  const [found, setFound] = useState(log.today);
  return <Panel titleId="new-defect" icon={Camera} title="Mangel erfassen" focusOnOpen
    caption={partName(part) + ' · ' + handoverName(protocol) + ' vom ' + date(protocol.date)}>
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      if (!photo) return;
      const data = new FormData(event.currentTarget);
      save({ defect: { handoverId: protocol.id, packageId: part.packageId, found, place: field(data, 'place'),
        description: field(data, 'description'), responsibleId: field(data, 'person'), due: field(data, 'due'), photo } },
      'Mangel mit Fotobeleg erfasst.', next => show(next.defects.at(-1)!.id));
    }}>
      <div className="crm-fields">
        <label>Festgestellt am<input type="date" required min={protocol.date} max={log.today}
          value={found} onChange={event => setFound(event.target.value)} /></label>
        <label>Genauer Ort<input name="place" required maxLength={180} placeholder="z. B. Ostseite, dritte Diele" /></label>
      </div>
      <label>Mangelbeschreibung<input name="description" required maxLength={800} /></label>
      <Assignment team={team} min={found} />
      <PhotoPicker {...controls} customer={record.project.customerId} project={record.project.id} site={part.siteId}
        page={page} photo={photo} select={select} />
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy || !photo}>Mangel speichern</button>
        <button className="craft-link" type="button" disabled={busy} onClick={back}>Abbrechen</button>
      </div>
    </form>
  </Panel>;
}

type CaseProps = InspectionControls & { item: Defect; part: Part; protocol: Handover };
type Edit = { kind: 'reassign'; team: Person[] } | { kind: 'repair'; page?: DocumentPage } | { kind: 'review' };

function CaseEditor({ item, part, editor, close, ...controls }: CaseProps & { editor: Edit; close: () => void }) {
  const { log, busy, save, record } = controls;
  const [photo, select] = useState<Photo | null>(null);
  const [pending, setPending] = useState(false);
  const [decision, choose] = useState('');
  const repair = editor.kind === 'repair';
  const review = editor.kind === 'review';
  const title = review ? 'Behebung prüfen' : repair ? 'Behebung melden' : 'Zuständigkeit und Frist ändern';
  const last = item.history.at(-1)!;
  return <Panel title={title} titleId="defect-entry" icon={review ? BadgeCheck : repair ? Hammer : UserRound} focusOnOpen>
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      const defectId = item.id;
      const day = field(data, 'day');
      const note = field(data, 'note');
      if (editor.kind === 'reassign') save({ reassign: { defectId, responsibleId: field(data, 'person'),
        due: field(data, 'due'), reason: note } }, 'Zuständigkeit und Frist gespeichert.', close);
      if (repair && !pending) save({ repair: { defectId, date: day, work: note, photo } },
        'Behebung gemeldet. Die Bestätigung durch eine andere Person steht aus.', close);
      if (review && decision) save({ review: { defectId, date: day, note, accepted: decision === 'yes' } },
        decision === 'yes' ? 'Erledigung bestätigt.' : 'Mangel zur Nacharbeit zurückgegeben.', close);
    }}>
      {editor.kind === 'reassign' ? <Assignment team={editor.team} user={item.responsible.userId} due={item.due} min={log.today} /> :
        <label>{review ? 'Geprüft am' : 'Behoben am'}<input type="date" name="day" required min={last.date}
          max={log.today} defaultValue={log.today} /></label>}
      {review && <><p>Gemeldete Arbeit vom {date(last.date)} · {last.note}</p>
        <label>Prüfergebnis<select required value={decision} onChange={event => choose(event.target.value)}>
          <option value="">Ergebnis wählen</option>
          <option value="yes">Erledigung bestätigen</option>
          <option value="no">Zur Nacharbeit zurückgeben</option>
        </select></label></>}
      <label>{review ? 'Prüfvermerk' : repair ? 'Ausgeführte Arbeiten' : 'Änderungsgrund'}
        <input required name="note" maxLength={editor.kind === 'reassign' ? 400 : 800} /></label>
      {editor.kind === 'repair' && editor.page && <PhotoPicker {...controls} page={editor.page} photo={photo} select={select}
        site={part.siteId} project={record.project.id} customer={record.project.customerId} optional pending={setPending} />}
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy || pending}>{review ? 'Prüfung speichern' : repair ? 'Behebung melden' : 'Änderung speichern'}</button>
        <button className="craft-link" type="button" disabled={busy} onClick={close}>Abbrechen</button>
      </div>
    </form>
  </Panel>;
}

export function DefectDetail(props: CaseProps) {
  const { item, part, protocol, log, busy, run, path, api, archived, record } = props;
  const [editor, edit] = useState<Edit>();
  const last = item.history.at(-1)!;
  const known = [record.leader, ...item.history.map(e => e.responsible), ...record.packages.map(p => p.responsible)];
  const user = (actor: string) => props.actor === actor ? 'Ihnen' :
    known.find(person => person?.userId === actor)?.name ?? 'Konto ' + actor.slice(-8);
  return <div className="work-pair">
    <div className="crm-stack">
      <Panel titleId="defect" title={item.description} icon={ClipboardList} focusOnOpen caption={partName(part)}>
        <div className="project-strip">
          <div className="org-unit"><small>Genauer Ort</small><strong>{item.place}</strong></div>
          <div className="org-unit"><small>Stand</small><DefectTag item={item} day={log.today} /></div>
          <div className="org-unit"><small>Verantwortlich</small><strong>{item.responsible.name}</strong></div>
          <div className="org-unit"><small>Beheben bis</small><strong>{date(item.due)}</strong></div>
        </div>
        <p className="crm-muted">{handoverName(protocol)} vom {date(protocol.date)} · Festgestellt am {date(item.found)}</p>
        {item.state === 'reported' && <p>Die Behebung wurde gemeldet. Eine unabhängige Bestätigung steht noch aus.</p>}
        {last.action === 'returned' && <p>Zur Nacharbeit zurückgegeben · {last.note}</p>}
        {!editor && !archived && <div className="org-actions">
          {item.canReport && <button className="craft-action primary" disabled={busy} onClick={() => {
            if (!log.rights.photos) edit({ kind: 'repair' });
            else void run(async () => edit({ kind: 'repair', page: await api<DocumentPage>(photoPath(record.project.id, part.siteId)) }),
              'Fotobelege für die Baustelle geladen.');
          }}><Hammer size={16} aria-hidden="true" />Behebung melden</button>}
          {item.canVerify && <button className="craft-action primary" disabled={busy} onClick={() => edit({ kind: 'review' })}>
            <CircleCheckBig size={16} aria-hidden="true" />Behebung prüfen</button>}
          {log.rights.defects && item.state === 'open' && <button className="craft-link" disabled={busy} onClick={() =>
            void run(async () => edit({ kind: 'reassign', team: await api<Person[]>(path + '/people') }), 'Team geladen.')}>
            Zuständigkeit oder Frist ändern</button>}
        </div>}
      </Panel>
      {editor && <CaseEditor {...props} editor={editor} close={() => edit(undefined)} />}
    </div>
    <Panel titleId="defect-history" title="Verlauf" icon={History}>
      <ol className="inspection-timeline">{item.history.map((event, i) => <li key={i} data-action={event.action}>
        <strong>{actions[event.action]}</strong>
        <small>{date(event.date)} · Von {user(event.actorId)} · {when(event.occurredAt)}</small>
        <p>{event.note}</p>
        {['opened', 'reassigned'].includes(event.action) && <small>{event.responsible.name} · Bis {date(event.due)}</small>}
        {event.photo ? <AttachedPhoto {...props} photo={event.photo} title={'Fotobeleg · ' + event.note} /> :
          event.hasPhoto && <small>Foto hinterlegt. Zum Öffnen fehlen Dokumentrechte.</small>}
      </li>)}</ol>
    </Panel>
  </div>;
}
