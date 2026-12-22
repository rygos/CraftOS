import { useState, type FormEvent } from 'react';
import { CalendarOff, RefreshCw } from 'lucide-react';
import { ActionButton, EmptyState, Panel } from './design';
import type { Employee } from './staff';

const kinds = { vacation: 'Urlaub', illness: 'Krankheit', school: 'Berufsschule' };
type Details = {
  kind: keyof typeof kinds; allDay: boolean; from: string; through: string; startAt: string | null; endAt: string | null;
};
export type Absence = {
  id: string; revision: number; details: Details; revoked: boolean; actorMembershipId: string; occurredAt: string;
};
type Props = {
  company: string; employee: Employee; history: Absence[]; editable: boolean; busy: boolean;
  back: () => void; reload: () => void; save: (suffix: string, body: object, notice: string) => void;
};
type Edit = { revoke: false; original?: Absence } | { revoke: true; original: Absence };
const timestamp = new Intl.DateTimeFormat('de-DE', {
  timeZone: 'Europe/Berlin', dateStyle: 'medium', timeStyle: 'long'
});

export function currentAbsences(history: Absence[]) {
  const latest = new Map<string, Absence>();
  for (const row of history) {
    if ((latest.get(row.id)?.revision ?? 0) < row.revision) latest.set(row.id, row);
  }
  return [...latest.values()].filter(row => !row.revoked)
    .sort((a, b) => b.details.from.localeCompare(a.details.from));
}

export function interval({ from, through, allDay, startAt, endAt }: Details) {
  const day = (date: string) => date.split('-').reverse().join('.');
  if (allDay) return day(from) + (from === through ? '' : ' bis ' + day(through)) + ' · ganztägig';
  return day(from) + ' ' + startAt + ' – ' + (from === through ? '' : day(through) + ' ') + endAt + ' Uhr';
}

export function AbsencePanel({ company, employee, history, editable, busy, back, reload, save }: Props) {
  const [edit, setEdit] = useState<Edit>();
  const [allDay, setAllDay] = useState(true);
  const [from, setFrom] = useState('');
  const [through, setThrough] = useState('');
  const caption = employee.name + ' · ' + employee.number + ' · ' + company;
  const open = (original?: Absence) => {
    setFrom(original?.details.from ?? '');
    setThrough(original?.details.through ?? '');
    setAllDay(original?.details.allDay ?? true);
    setEdit({ revoke: false, original });
  };
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy || !editable || !edit) return;
    const original = edit.original;
    if (edit.revoke) {
      save('/' + edit.original.id + '/revoke', { revision: edit.original.revision }, 'Abwesenheit widerrufen.');
      return;
    }
    const data = new FormData(event.currentTarget);
    const details = { kind: data.get('kind'), from, through, allDay,
      startAt: data.get('startAt'), endAt: data.get('endAt') };
    if (original) save('/' + original.id, { revision: original.revision, details }, 'Abwesenheit korrigiert.');
    else save('', details, 'Abwesenheit erfasst.');
  }

  if (edit) return <Panel titleId="absence-edit" icon={CalendarOff} caption={caption} focusOnOpen
    title={edit.revoke ? 'Abwesenheit widerrufen' : edit.original ? 'Abwesenheit korrigieren' : 'Abwesenheit erfassen'}>
    <form className="staff-editor" autoComplete="off" onSubmit={submit}>
      {edit.revoke ? <>
        <strong>{kinds[edit.original.details.kind]} · {interval(edit.original.details)}</strong>
        <p>Der Widerruf beendet diese Sperre endgültig. Die Historie bleibt erhalten.
          Andere Sperren gelten weiterhin.</p>
      </> : <>
        <label>Abwesenheitsart<select name="kind" defaultValue={edit.original?.details.kind ?? ''} required disabled={busy}>
          <option value="">Art wählen…</option>
          {Object.entries(kinds).map(([key, label]) => <option key={key} value={key}>{label}</option>)}
        </select></label>
        <label className="permission-check"><input type="checkbox" checked={allDay} disabled={busy}
          onChange={event => setAllDay(event.currentTarget.checked)} />Ganztägig</label>
        <div className="crm-fields">
          <label>Von<input type="date" value={from} min="2000-01-01" max="2199-12-31" required readOnly={busy}
            onChange={event => {
              const date = event.currentTarget.value;
              if (!through || through === from) setThrough(date);
              setFrom(date);
            }} /></label>
          <label>Bis<input type="date" value={through} min={from || '2000-01-01'} max="2199-12-31" required
            readOnly={busy} onChange={event => setThrough(event.currentTarget.value)} /></label>
          {!allDay && <>
            <label>Beginn in Berlin<input type="time" name="startAt" defaultValue={edit.original?.details.startAt ?? ''}
              required readOnly={busy} /></label>
            <label>Ende in Berlin<input type="time" name="endAt" defaultValue={edit.original?.details.endAt ?? ''}
              required readOnly={busy} /></label>
          </>}
        </div>
        <p>{allDay ? 'Der letzte Tag zählt vollständig in Berliner Ortszeit.' :
          'Ab dem Ende ist eine neue Planung möglich. Doppelte und fehlende Ortszeiten sind gesperrt.'}</p>
        <p>Die Disposition sieht nur die Belegung. Bestehende Einsätze bleiben erhalten und werden bei Konflikten
          zur Prüfung markiert.</p>
      </>}
      <div className="org-actions">
        <button className="craft-action primary" aria-disabled={busy}>{edit.revoke ? 'Widerruf bestätigen' : 'Speichern'}</button>
        <ActionButton disabled={busy} onClick={() => setEdit(undefined)}>Abbrechen</ActionButton>
        <ActionButton disabled={busy} onClick={reload}>Neu laden</ActionButton>
      </div>
    </form>
  </Panel>;

  const rows = currentAbsences(history);
  return <Panel titleId="staff-absences" title="Abwesenheiten" icon={CalendarOff} caption={caption} focusOnOpen
    actions={<>
      <ActionButton disabled={busy} onClick={reload}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
      <ActionButton disabled={busy} onClick={back}>Zum Verzeichnis</ActionButton>
    </>}>
    {editable && <div className="org-actions">
      <ActionButton disabled={busy} onClick={() => open()}>Abwesenheit erfassen</ActionButton>
    </div>}
    <h3>Zeiträume ohne Widerruf · Berlin</h3>
    {!rows.length && <EmptyState>Keine Abwesenheiten ohne Widerruf.</EmptyState>}
    {rows.map(row => {
      const label = kinds[row.details.kind] + ' · ' + interval(row.details);
      return <div key={row.id} className="record-tools absence-row">
        <div className="org-unit"><strong>{kinds[row.details.kind]}</strong>
          <span>{interval(row.details)} · Stand {row.revision}</span></div>
        {editable && <div className="org-actions">
          <ActionButton disabled={busy} aria-label={'Korrigieren · ' + label} onClick={() => open(row)}>Korrigieren</ActionButton>
          <ActionButton disabled={busy} aria-label={'Widerrufen · ' + label}
            onClick={() => setEdit({ revoke: true, original: row })}>Widerrufen</ActionButton>
        </div>}
      </div>;
    })}
    {!!history.length && <details className="absence-history">
      <summary>Historie ({history.length})</summary>
      {history.map(row => <div key={row.id + '/' + row.revision} className="org-unit">
        <strong>{kinds[row.details.kind]} · {row.revoked ? 'Widerrufen' : row.revision === 1 ? 'Erfasst' : 'Korrigiert'}
          {' · Stand ' + row.revision}</strong>
        <span>{interval(row.details)} · {timestamp.format(new Date(row.occurredAt))}</span>
        <small>Eintrag {row.id} · Bearbeitet durch Mitglied {row.actorMembershipId}</small>
      </div>)}
    </details>}
  </Panel>;
}
