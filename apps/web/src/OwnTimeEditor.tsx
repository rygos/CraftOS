import { useRef, useState } from 'react';
import { Clock3, Plus, Trash2 } from 'lucide-react';
import { dayInBerlin } from './calendar';
import { ContextHelp } from './ContextHelp';
import { ActionButton, Panel } from './design';
import type { StockControls } from './stock';
import type { TemplateCompany } from './templates';
import { berlinChoices, ownTimesPath, recording, timeDraft, timeKinds, type LocalInterval,
  type LocalPoint, type Recording, type Sheet, type TimeKind } from './ownTimes';

type Props = Omit<StockControls, 'file'> & { company: TemplateCompany; saved: (sheet: Sheet) => void; back: () => void };

export function Point({ label, value, change }: {
  label: string; value: LocalPoint; change: (next: LocalPoint) => void;
}) {
  const choices = berlinChoices(value);
  return <div className="own-time-point">
    <label>{label} · Datum<input type="date" required value={value.day}
      onChange={event => change({ day: event.currentTarget.value, clock: value.clock })} /></label>
    <label>{label} · Uhrzeit<input type="text" required placeholder="HH:MM"
      value={value.clock} onChange={event => change({ day: value.day, clock: event.currentTarget.value })} /></label>
    {choices && choices.length > 1 && <label>{label} · UTC-Versatz
      <select required value={value.offset ?? ''} onChange={event => change({ ...value, offset: event.currentTarget.value })}>
        <option value="">Uhrzeit wählen</option>
        {choices.map((choice, i) => <option key={choice.offset} value={choice.offset}>
          {i === 0 ? 'Erstes Mal' : 'Zweites Mal'} · UTC{choice.offset}
        </option>)}
      </select>
    </label>}
    {choices?.length === 0 && <span role="status">Diese Ortszeit gibt es in Berlin nicht.</span>}
  </div>;
}

function empty(start: LocalPoint): LocalInterval {
  return { kind: 'Work', start, end: { day: start.day, clock: '' } };
}

export function OwnTimeEditor({ company, api, busy, clear, run, saved, back }: Props) {
  const [rows, setRows] = useState(() => [empty({ day: dayInBerlin(new Date()), clock: '' })]);
  const [problem, setProblem] = useState('');
  const previous = useRef<Recording | undefined>(undefined);

  function edit(next: LocalInterval[]) {
    if (busy) return;
    clear();
    setProblem('');
    setRows(next);
  }

  function update(i: number, changes: Partial<LocalInterval>) {
    const row = rows[i];
    const next = { ...row, ...changes };
    if (changes.start && row.start.day !== next.start.day && row.start.day === row.end.day)
      next.end = { day: next.start.day, clock: row.end.clock };
    edit(rows.with(i, next));
  }

  return <Panel titleId="own-time-new" title="Zeit erfassen" icon={Clock3} focusOnOpen
    caption={company.name + ' · Ortszeit Berlin'}>
    <form className="own-time-form" autoComplete="off" onSubmit={event => {
      event.preventDefault();
      if (busy) return;
      const draft = timeDraft(rows);
      if (typeof draft === 'string') { setProblem(draft); return; }
      const input = recording(draft, previous.current);
      previous.current = input;
      void run(async () => {
        saved(await api<Sheet>(ownTimesPath(company.id), 'POST', input));
      }, 'Zeitaufzeichnung gespeichert.', 'Bitte prüfen Sie die Zeitangaben.', {
        activity: 'Zeitaufzeichnung wird gespeichert …',
        conflict: 'Der Zeitraum überschneidet sich mit einer Aufzeichnung oder die Anfrage wurde bereits anders gespeichert.',
        interrupted: 'Die Bestätigung fehlt. Sie können die unveränderten Angaben erneut senden.'
      });
    }}>
      <div className="context-help-field-heading">
        <p>Uhrzeit als 08:30 eingeben. Bei Bedarf Sekunden und bis zu sieben Nachkommastellen ergänzen.
          Über Mitternacht das Enddatum ändern.</p>
        <ContextHelp topic="Berliner Datum und Zeitumstellung"
          text="Geben Sie den tatsächlichen Beginn und das Ende in Berliner Ortszeit an, unabhängig von der Gerätezeitzone. Über Mitternacht wählen Sie den Folgetag als Enddatum. Bei der Zeitumstellung im Herbst wählen Sie den UTC-Versatz. Von 02:30 UTC+02:00 bis 02:30 UTC+01:00 dauert der Abschnitt eine Stunde. Im Frühjahr übersprungene Uhrzeiten sind ungültig." />
      </div>
      {rows.map((row, i) => <fieldset key={i} disabled={busy}>
        <legend>Abschnitt {i + 1}</legend>
        <div className="own-time-kind">
          <label>Zeitart<select value={row.kind}
            onChange={event => update(i, { kind: event.currentTarget.value as TimeKind })}>
            {Object.entries(timeKinds).map(([kind, title]) => <option key={kind} value={kind}>{title}</option>)}
          </select></label>
          {rows.length > 1 && <ActionButton onClick={() => edit(rows.filter((_, index) => index !== i))}
            aria-label={'Abschnitt ' + (i + 1) + ' entfernen'}><Trash2 aria-hidden="true" size={16} />Entfernen</ActionButton>}
        </div>
        <Point label="Beginn" value={row.start} change={start => update(i, { start })} />
        <Point label="Ende" value={row.end} change={end => update(i, { end })} />
      </fieldset>)}
      <div className="org-actions">
        <ActionButton disabled={busy} onClick={() => edit([...rows, empty(rows.at(-1)!.end)])}>
          <Plus size={16} aria-hidden="true" />Abschnitt hinzufügen
        </ActionButton>
      </div>
      <div className="context-help-field-heading">
        <p>Vom ersten Beginn bis zum letzten Ende entsteht eine gemeinsame Aufzeichnung. Lücken zählen
          zu keiner Zeitart. Prüfen Sie alle Angaben vor dem Speichern. Die ursprüngliche Aufzeichnung bleibt erhalten.</p>
        <ContextHelp topic="Zeitarten und Lücken"
          text="Für eine durchgehende Zeit genügt ein Abschnitt. Für einen Wechsel zwischen Arbeit, Fahrt und Pause fügen Sie einen Abschnitt hinzu. Er beginnt zunächst am bisherigen Ende. Eine Lücke von 10:15 bis 10:30 liegt innerhalb der Aufzeichnung, zählt aber für keine der drei Summen. „Zeit speichern“ erfasst Ihre eigene Zeit ohne Projektzuordnung oder Freigabe." />
      </div>
      {problem && <p role="alert" className="own-time-problem">{problem}</p>}
      <div className="org-actions">
        <button className="craft-action primary" type="submit" aria-disabled={busy}>Zeit speichern</button>
        <ActionButton disabled={busy} onClick={back}>Abbrechen</ActionButton>
      </div>
    </form>
  </Panel>;
}
