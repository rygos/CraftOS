import { useState, type FormEvent } from 'react';
import { BookOpenCheck, RefreshCw } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import type { Employee, StaffAccess } from './staff';
import { assignments, period, type QualificationFile, type QualificationType,
  type QualificationVersion } from './qualifications';

type Props = {
  access: StaffAccess; company: string; employee?: Employee; file: QualificationFile; busy: boolean;
  back: () => void; reload: () => void; save: (suffix: string, body: object, notice: string) => void;
};
type Edit = { kind: 'type'; original?: QualificationType }
  | { kind: 'assign'; original?: QualificationVersion } | { kind: 'revoke'; original: QualificationVersion };
const auditTime = new Intl.DateTimeFormat('de-DE', {
  timeZone: 'Europe/Berlin', dateStyle: 'medium', timeStyle: 'long'
});

export function QualificationPanel({ access, company, employee, file, busy, back, reload, save }: Props) {
  const [edit, setEdit] = useState<Edit>();
  const [start, setStart] = useState('');
  const active = file.types.filter(t => t.active);
  const rows = assignments(file.history);
  const caption = employee ? employee.name + ' · ' + employee.number + ' · ' + company : 'Alle Gesellschaften des Mandanten';
  const actions = <>
    <ActionButton disabled={busy} onClick={reload}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
    <ActionButton disabled={busy} onClick={back}>Zum Verzeichnis</ActionButton>
  </>;
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy || !edit) return;
    const data = new FormData(event.currentTarget);
    const suffix = edit.original ? '/' + edit.original.id : '';
    if (edit.kind === 'type') {
      const name = String(data.get('name')).trim();
      save(suffix, edit.original ? { name, revision: edit.original.revision, active: data.has('active') }
        : { name }, 'Qualifikationsart gespeichert.');
    } else if (edit.kind === 'revoke') {
      save(suffix + '/revoke', { revision: edit.original.revision }, 'Zuordnung widerrufen.');
    } else {
      const dates = { validFrom: start, validThrough: data.get('end') };
      if (edit.original) {
        save(suffix, { ...dates, revision: edit.original.revision }, 'Zeitraum korrigiert.');
      } else {
        const kind = active.find(t => t.id === data.get('type'));
        if (kind) save('', { ...dates, qualificationId: kind.id, kindRevision: kind.revision }, 'Qualifikation zugeordnet.');
      }
    }
  }

  if (edit) return <Panel titleId="qualification-edit" icon={BookOpenCheck} caption={caption} focusOnOpen
    title={edit.kind === 'type' ? edit.original ? 'Qualifikationsart bearbeiten' : 'Qualifikationsart anlegen'
      : edit.kind === 'revoke' ? 'Zuordnung widerrufen' : edit.original ? 'Zeitraum korrigieren' : 'Qualifikation zuordnen'}>
    <form className="staff-editor" onSubmit={submit}>
      {edit.kind === 'type' ? <>
        <p>Nur eine neutrale Bezeichnung eingeben. Aktive Arten gelten für alle Gesellschaften dieses Mandanten.</p>
        <label>Bezeichnung<input name="name" maxLength={90} required readOnly={busy} autoComplete="off"
          defaultValue={edit.original?.name} /></label>
        {edit.original && <>
          <label className="permission-check"><input type="checkbox" name="active" disabled={busy}
            defaultChecked={edit.original.active} />Für neue Zuordnungen und Einsätze anbieten</label>
          <p>Bestehende Zuordnungen und Pflichten bleiben bei Deaktivierung bestehen.</p>
        </>}
      </> : <>
        {edit.original ? <div className="org-unit">
          <strong>{file.types.find(t => t.id === edit.original?.qualificationId)?.name ?? edit.original.name}</strong>
          <span>{period(edit.original)} · Stand {edit.original.revision}</span></div> :
          <label>Qualifikationsart<select name="type" defaultValue="" required disabled={busy}>
            <option value="">Art wählen…</option>
            {active.map(t => <option key={t.id} value={t.id}>{t.name}</option>)}
          </select></label>}
        {edit.kind === 'revoke' ? <p>Der Widerruf beendet diese Zuordnung endgültig. Die Historie bleibt erhalten.
          Eine erneute Erteilung benötigt eine neue Zuordnung.</p> : <>
          <div className="crm-fields">
            <label>Gültig ab<input type="date" min="2000-01-01" max="2199-12-31" required readOnly={busy}
              value={start} onChange={event => setStart(event.currentTarget.value)} /></label>
            <label>Gültig bis<input name="end" type="date" min={start || '2000-01-01'} max="2199-12-31" required
              readOnly={busy} defaultValue={edit.original?.validThrough} /></label>
          </div>
          <p>Beide Tage zählen vollständig in Berliner Ortszeit.</p>
        </>}
        {edit.original && <p>Entsteht eine Lücke, erscheinen betroffene künftige Einsätze zur erneuten Prüfung.
          Die Buchungen bleiben bestehen.</p>}
      </>}
      <div className="org-actions">
        <button className="craft-action primary" aria-disabled={busy}>{edit.kind === 'revoke' ?
          'Widerruf bestätigen' : 'Speichern'}</button>
        <ActionButton disabled={busy} onClick={() => setEdit(undefined)}>Abbrechen</ActionButton>
        <ActionButton disabled={busy} onClick={reload}>Neu laden</ActionButton>
      </div>
    </form>
  </Panel>;

  if (!employee) return <Panel titleId="qualification-types" title="Qualifikationsarten" caption={caption}
    icon={BookOpenCheck} actions={actions} focusOnOpen>
    {access.canManageQualifications && <div className="org-actions">
      <ActionButton disabled={busy} onClick={() => setEdit({ kind: 'type' })}>Art anlegen</ActionButton>
    </div>}
    {!file.types.length && <EmptyState>Noch keine Qualifikationsarten vorhanden.</EmptyState>}
    {file.types.map(type => <div key={type.id} className="record-tools qualification-row">
      <strong>{type.name}</strong><div className="org-actions">
        <Tag tone={type.active ? 'success' : 'neutral'}>{type.active ? 'Aktiv' : 'Inaktiv'}</Tag>
        {access.canManageQualifications && <ActionButton disabled={busy} aria-label={type.name + ' bearbeiten'}
          onClick={() => setEdit({ kind: 'type', original: type })}>Bearbeiten</ActionButton>}
      </div>
    </div>)}
  </Panel>;

  return <Panel titleId="staff-qualifications" title="Qualifikationen" caption={caption} icon={BookOpenCheck}
    actions={actions} focusOnOpen>
    {access.canEditQualifications && (active.length ? <div className="org-actions">
      <ActionButton disabled={busy} onClick={() => { setStart(''); setEdit({ kind: 'assign' }); }}>
        Qualifikation zuordnen</ActionButton></div> : <p>Für neue Zuordnungen ist eine aktive Qualifikationsart nötig.</p>)}
    <h3>Zuordnungen ohne Widerruf</h3>
    {!rows.length && <EmptyState>Keine Zuordnungen ohne Widerruf.</EmptyState>}
    {rows.map(row => {
      const type = file.types.find(t => t.id === row.qualificationId);
      const title = type?.name ?? row.name;
      return <div key={row.id} className="record-tools qualification-row">
        <div className="org-unit"><strong>{title}{type?.active === false && ' · Inaktive Art'}</strong>
          <span>{period(row)} · Stand {row.revision}</span></div>
        {access.canEditQualifications && <div className="org-actions">
          <ActionButton disabled={busy} aria-label={'Korrigieren · ' + title + ' · ' + period(row)}
            onClick={() => { setStart(row.validFrom); setEdit({ kind: 'assign', original: row }); }}>Korrigieren</ActionButton>
          <ActionButton disabled={busy} aria-label={'Widerrufen · ' + title + ' · ' + period(row)}
            onClick={() => setEdit({ kind: 'revoke', original: row })}>Widerrufen</ActionButton>
        </div>}
      </div>;
    })}
    {!!file.history.length && <details className="qualification-history">
      <summary>Historie ({file.history.length})</summary>
      {file.history.map(row => <div key={row.id + '/' + row.revision} className="org-unit">
        <strong>{row.name} · {row.revoked ? 'Widerrufen' : row.revision === 1 ? 'Zugeordnet' : 'Korrigiert'} · Stand {row.revision}</strong>
        <span>{period(row)} · {auditTime.format(new Date(row.occurredAt))}</span>
        <small>Zuordnung {row.id} · Bearbeitet durch Mitglied {row.actorMembershipId}</small>
      </div>)}
    </details>}
  </Panel>;
}
