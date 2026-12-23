import { useState, type FormEvent } from 'react';
import { CalendarRange } from 'lucide-react';
import { ActionButton, EmptyState, Panel } from './design';
import { ContextHelp } from './ContextHelp';
import { berlinLabel } from './ownTimes';
import type { Employee } from './staff';
import { assignmentLabel, credit, latest, modelDraft, modelKey, modelTitle, pin, weekdays,
  type Assignment, type WorkModel, type WorkModels } from './workModels';

type Props = {
  company: string; employee?: Employee; data: WorkModels; editable: boolean; busy: boolean;
  back: () => void; reload: () => void; save: (suffix: string, body: object, notice: string) => void;
};
type Edit = { kind: 'model'; original?: WorkModel } | { kind: 'assign'; original?: Assignment }
  | { kind: 'revoke'; original: Assignment };
const days = Object.keys(weekdays) as (keyof typeof weekdays)[];
const kinds = Object.keys(credit) as (keyof typeof credit)[];

function ModelSummary({ row }: { row: WorkModel }) {
  const d = row.details;
  return <>
    <strong>{modelTitle(row)}</strong>
    <span>Soll in Minuten · {days.map(key => weekdays[key].slice(0, 2) + ' ' + d.targets[key]).join(' · ')}</span>
    <span>Ist und Höchstzeit · {kinds.filter(k => d[k]).map(k => credit[k]).join(', ')} ·
      Höchstzeit {d.maximumShiftMinutes} Min. · Mindestruhe {d.minimumRestMinutes} Min.</span>
  </>;
}

export function WorkModelFields({ row, busy }: { row?: WorkModel; busy: boolean }) {
  const d = row?.details;
  return <>
    <label>Modellname<input name="name" required maxLength={90} readOnly={busy} defaultValue={d?.name} /></label>
    <p>Für jeden Wochentag das Soll in ganzen Minuten eintragen. Für Tage ohne Soll ausdrücklich 0 eintragen.</p>
    <ContextHelp topic="Soll pro Wochentag" text="Das Soll ist die vereinbarte Dauer für den jeweiligen Wochentag: acht Stunden entsprechen 480 Minuten. Ein freier Tag erhält 0. Das Modell dient dem Vergleich und verändert keine gespeicherte Arbeitszeit." />
    <div className="crm-fields">
      {days.map(key => <label key={key}>{weekdays[key]} · Soll in Min.
        <input name={key} type="number" min="0" max="1440" required readOnly={busy} defaultValue={d?.targets[key]} />
      </label>)}
    </div>
    <p>Die angerechneten Zeitarten bestimmen sowohl das Ist als auch den Vergleich mit der Höchstzeit je Schicht.</p>
    <ContextHelp topic="Anrechenbare Zeitarten" text="Mindestens eine Zeitart muss angerechnet werden. Arbeit, Fahrt und Pause bleiben getrennt erfasst; welche davon für das Ist und die Höchstzeit zählt, bestimmen hier die betrieblichen Vorgaben. Schichtlücken zählen nicht zum Ist." />
    <div className="crm-fields">
      {kinds.map(k => <label key={k}>{credit[k]} anrechnen
        <select name={k} required disabled={busy} defaultValue={d ? d[k] ? 'yes' : 'no' : ''}>
          <option value="">Auswählen…</option><option value="yes">Ja</option><option value="no">Nein</option>
        </select></label>)}
      <label>Höchstzeit je Schicht in Min.<input type="number" name="maximumShiftMinutes" min="1"
        required readOnly={busy} defaultValue={d?.maximumShiftMinutes} /></label>
      <label>Mindestruhe in Min.<input type="number" name="minimumRestMinutes" min="1" required
        readOnly={busy} defaultValue={d?.minimumRestMinutes} /></label>
    </div>
    <ContextHelp topic="Regelwarnungen" text="Höchstzeit bezieht sich auf die ganze Schicht, Mindestruhe auf den Abstand zur vorherigen Schicht. Die eingetragenen Werte prüfen Warnungen. Eine Warnung ändert keine Zeiten, gibt keinen Monat frei und ersetzt keine fachliche Prüfung." />
    {row && <p>Die neue Version gilt erst bei ausdrücklicher Zuordnung. Vorhandene Zuordnungen behalten ihre Version.</p>}
  </>;
}

export function WorkModelPanel({ company, employee, data, editable, busy, back, reload, save }: Props) {
  const [edit, setEdit] = useState<Edit>();
  const [error, setError] = useState('');
  const models = latest(data.models);
  const current = latest(data.assignments).filter(a => !a.revoked)
    .sort((a, b) => a.details.from.localeCompare(b.details.from));
  const names = new Map(data.models.map(m => [modelKey(m), modelTitle(m)]));
  const label = (row: Assignment) => names.get(pin(row)) ?? 'Modellversion nicht verfügbar';
  const caption = employee ? employee.name + ' · ' + employee.number + ' · ' + company : company;

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!edit || busy || !editable) return;
    const form = new FormData(event.currentTarget);
    const previous = edit.original;
    if (edit.kind === 'revoke') {
      save('/' + edit.original.id + '/revoke', { revision: edit.original.revision }, 'Zuordnung widerrufen.');
      return;
    }
    let details;
    if (edit.kind === 'model') {
      details = modelDraft(form);
      if (typeof details === 'string') return setError(details);
    } else {
      const model = data.models.find(m => modelKey(m) === form.get('profile'));
      const from = String(form.get('from') ?? '');
      const untilExclusive = String(form.get('untilExclusive') ?? '') || null;
      if (!model || !from || (untilExclusive && untilExclusive <= from))
        return setError('Bitte eine Modellversion und einen gültigen Zeitraum wählen. Das Ende muss nach dem Beginn liegen.');
      details = { modelId: model.id, modelRevision: model.revision, from, untilExclusive };
    }
    save(previous ? '/' + previous.id : '', previous ? { revision: previous.revision, details } : details,
      edit.kind === 'model' ? 'Wochenmodell gespeichert.' : 'Modellzuordnung gespeichert.');
  }

  if (edit) {
    const assigned = edit.kind === 'assign' && edit.original ? pin(edit.original) : '';
    const choices = data.models.filter(m => modelKey(m) === assigned || models.includes(m));
    return <Panel titleId="work-model-edit" icon={CalendarRange} focusOnOpen caption={caption}
      title={edit.kind === 'model' ? edit.original ? 'Neue Modellversion' : 'Wochenmodell anlegen'
        : edit.kind === 'revoke' ? 'Zuordnung widerrufen' : edit.original ? 'Zuordnung korrigieren' : 'Wochenmodell zuordnen'}>
      <form className="staff-editor" autoComplete="off" onSubmit={submit} onChange={() => setError('')}>
        {edit.kind === 'model' ? <WorkModelFields row={edit.original} busy={busy} /> : edit.kind === 'revoke' ? <>
          <strong>{label(edit.original)} · {assignmentLabel(edit.original)}</strong>
          <p>Der Widerruf entfernt die Zuordnung für den gesamten Zeitraum aus der Auswertung.
            Die Historie bleibt erhalten. Für ein Ende ab einem bestimmten Tag die Zuordnung korrigieren.</p>
        </> : <>
          <label>Modellversion<select name="profile" disabled={busy} required defaultValue={assigned}>
            <option value="">Modell wählen…</option>
            {choices.map(m => <option key={modelKey(m)} value={modelKey(m)}>{modelTitle(m)}</option>)}
          </select></label>
          <div className="crm-fields">
            <label>Gültig ab<input type="date" name="from" min="2000-01-01" max="2199-12-31" required
              readOnly={busy} defaultValue={edit.original?.details.from} /></label>
            <label>Ende ausschließlich<input type="date" name="untilExclusive" min="2000-01-02" max="2200-01-01"
              readOnly={busy} defaultValue={edit.original?.details.untilExclusive ?? ''} /></label>
          </div>
          <ContextHelp topic="Modellversion und Gültigkeit" text="Die zugeordnete Version bleibt maßgeblich, auch wenn eine neuere existiert. Das Ende ist der erste nicht mehr gültige Berliner Kalendertag: endet die alte Zuordnung am 11. Januar, beginnt die neue frühestens am 11. Januar. Ein leeres Ende gilt unbefristet." />
          <p>Berliner Kalendertage. Ein leeres Ende gilt unbefristet. Für einen Wechsel den ersten Tag des
            neuen Modells als Ende der alten Zuordnung und als Beginn der neuen Zuordnung eintragen.</p>
          {edit.original && <p>Die Korrektur ersetzt den bisherigen Zeitraum in der Auswertung, auch für zurückliegende Tage.</p>}
        </>}
        {error && <p role="alert">{error}</p>}
        <div className="org-actions">
          <button className="craft-action primary" type="submit" aria-disabled={busy}>
            {edit.kind === 'revoke' ? 'Widerruf bestätigen' : 'Speichern'}</button>
          <ActionButton disabled={busy} onClick={() => { setEdit(undefined); setError(''); }}>Abbrechen</ActionButton>
        </div>
      </form>
    </Panel>;
  }

  const history = employee ? data.assignments : data.models;
  return <Panel titleId="work-models" icon={CalendarRange} caption={caption} focusOnOpen
    title={employee ? 'Modellzuordnungen' : 'Wochenmodelle'} actions={<>
      <ActionButton disabled={busy} onClick={reload}>Aktualisieren</ActionButton>
      <ActionButton disabled={busy} onClick={back}>Zum Verzeichnis</ActionButton>
    </>}>
    {editable && (!employee || employee.active && models.length > 0) && <div className="org-actions">
      <ActionButton disabled={busy} onClick={() => setEdit(employee ? { kind: 'assign' } : { kind: 'model' })}>
        {employee ? 'Wochenmodell zuordnen' : 'Wochenmodell anlegen'}</ActionButton>
    </div>}
    {!models.length && <EmptyState>In dieser Gesellschaft ist kein Wochenmodell hinterlegt.</EmptyState>}
    {employee && <h3>Zeiträume ohne Widerruf · Berlin</h3>}
    {employee && !!models.length && !current.length && <EmptyState>Keine Zuordnung ohne Widerruf.</EmptyState>}
    {employee ? current.map(a => <div key={a.id} className="record-tools absence-row">
      <div className="org-unit"><strong>{label(a)}</strong><span>{assignmentLabel(a)} · Stand {a.revision}</span></div>
      {editable && <div className="org-actions">
        {employee.active && <ActionButton disabled={busy} aria-label={'Korrigieren · ' + label(a) + ' · ' + assignmentLabel(a)}
          onClick={() => setEdit({ kind: 'assign', original: a })}>Korrigieren</ActionButton>}
        <ActionButton disabled={busy} aria-label={'Widerrufen · ' + label(a) + ' · ' + assignmentLabel(a)}
          onClick={() => setEdit({ kind: 'revoke', original: a })}>Widerrufen</ActionButton>
      </div>}
    </div>) : models.map(row => <div key={row.id} className="record-tools absence-row">
      <div className="org-unit"><ModelSummary row={row} /></div>
      {editable && <ActionButton aria-label={'Neue Version · ' + row.details.name} disabled={busy}
        onClick={() => setEdit({ kind: 'model', original: row })}>Neue Version</ActionButton>}
    </div>)}
    {!!history.length && <details className="absence-history">
      <summary>Historie ({history.length})</summary>
      {history.map(row => <div className="org-unit" key={row.id + '/' + row.revision}>
        {'revoked' in row ? <strong>{label(row)} · {assignmentLabel(row)} · Stand {row.revision}
          {row.revoked && ' · Widerrufen'}</strong> : <ModelSummary row={row} />}
        <small>{berlinLabel(row.occurredAt)} · Bearbeitet durch Mitglied {row.actorMembershipId}</small>
      </div>)}
    </details>}
  </Panel>;
}
