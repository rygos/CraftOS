import { useState, type FormEvent } from 'react';
import { CalendarClock } from 'lucide-react';
import { dayInBerlin } from './calendar';
import { ActionButton, Panel } from './design';
import { berlinLabel, durationLabel } from './ownTimes';
import type { StockControls } from './stock';
import type { TemplateCompany } from './templates';

type Warning = {
  kind: 'MinimumRest' | 'MaximumPerShift'; start: string; end: string; actualTicks: string; limitTicks: string;
};
type Shift = {
  sheetId: string; version: number; start: string; end: string; rulesClear: boolean;
  restTicks: string | null; warnings: Warning[];
};
type AppliedModel = {
  name: string; modelRevision: number; assignmentRevision: number; creditWork: boolean; creditTravel: boolean;
  creditBreak: boolean; maximumShiftMinutes: number; minimumRestMinutes: number;
};
const unavailable = {
  MissingModel: 'Für diesen Tag ist kein Arbeitszeitmodell zugeordnet.',
  AmbiguousModel: 'Für diesen Tag ist das Arbeitszeitmodell nicht eindeutig.',
  UnreachableTarget: 'Das Soll ist länger als dieser Berliner Kalendertag.',
  NoActivity: 'Für diesen Tag sind keine Zeitabschnitte erfasst.',
};
export type WorkDay = {
  day: string; start: string; end: string; evaluatedAt: string;
  status: 'Available' | keyof typeof unavailable; model: AppliedModel | null;
  totalsTicks: { work: string; travel: string; break: string }; gapsTicks: string;
  targetTicks: string | null; creditedTicks: string | null; differenceTicks: string | null; overtimeTicks: string | null;
  shifts: Shift[];
};

function duration(ticks: string | null, signed = false) {
  if (ticks == null) return 'Offen';
  if (ticks.startsWith('-')) return '−' + durationLabel(ticks.slice(1));
  return (signed && ticks !== '0' ? '+' : '') + durationLabel(ticks);
}

export function WorkDayResult({ result }: { result: WorkDay }) {
  const model = result.model;
  return <>
    <p>Ausgewertet am {berlinLabel(result.evaluatedAt)} · Wirksame Zeiten in Berlin</p>
    {model && <>
      <strong>{model.name} · Profilversion {model.modelRevision} · Zuordnungsversion {model.assignmentRevision}</strong>
      <p>Für Ist und Höchstzeit zählen {[
        model.creditWork && 'Arbeit', model.creditTravel && 'Fahrt', model.creditBreak && 'Pause',
      ].filter(Boolean).join(', ')}. Höchstzeit je Schicht {model.maximumShiftMinutes} Min. ·
        Mindestruhe {model.minimumRestMinutes} Min.</p>
    </>}
    {result.status !== 'Available' && <p role="status">{unavailable[result.status]} Der Saldo bleibt offen.</p>}
    <dl className="own-time-totals">
      <div><dt>Arbeit</dt><dd>{duration(result.totalsTicks.work)}</dd></div>
      <div><dt>Fahrt</dt><dd>{duration(result.totalsTicks.travel)}</dd></div>
      <div><dt>Pause</dt><dd>{duration(result.totalsTicks.break)}</dd></div>
      <div><dt>Schichtlücken</dt><dd>{duration(result.gapsTicks)}</dd></div>
      <div><dt>Soll</dt><dd>{duration(result.targetTicks)}</dd></div>
      <div><dt>Anrechenbares Ist</dt><dd>{duration(result.creditedTicks)}</dd></div>
      <div><dt>Differenz</dt><dd>{duration(result.differenceTicks, true)}</dd></div>
      <div><dt>Rechnerische Überstunden</dt><dd>{duration(result.overtimeTicks)}</dd></div>
    </dl>
    {result.shifts.length > 0 && <h3>Ganze Schichten und Ruhezeiten</h3>}
    {result.shifts.map(s => <section key={s.sheetId}>
      <h4>{berlinLabel(s.start)} bis {berlinLabel(s.end)} · {s.version ? 'Korrektur ' + s.version : 'Original'}</h4>
      <p>{s.restTicks == null ? 'Keine Vorgängerschicht bekannt. Ruhezeit ungeprüft.' :
        'Ruhe seit der vorherigen Schicht · ' + duration(s.restTicks)}</p>
      {!s.rulesClear && <p>Schichtprüfung offen. Die Regeln sind für die ganze Schicht nicht eindeutig.</p>}
      {s.warnings.map(w => <p key={w.kind}>
        <strong>{w.kind === 'MinimumRest' ? 'Mindestruhe unterschritten' : 'Höchstzeit überschritten'}</strong>
        {' · '}{duration(w.actualTicks)} gemessen · Grenze {duration(w.limitTicks)}
        <br />{berlinLabel(w.start)} bis {berlinLabel(w.end)}
      </p>)}
      {s.rulesClear && s.warnings.length === 0 && <p>Keine Warnung für die geprüften Grenzen.</p>}
    </section>)}
  </>;
}

type Props = Omit<StockControls, 'file'> & { company: TemplateCompany; back: () => void };

export function OwnWorkDayPanel({ api, run, busy, company, clear, back }: Props) {
  const [day, setDay] = useState(() => dayInBerlin(new Date()));
  const [result, setResult] = useState<WorkDay>();
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy) return;
    setResult(undefined);
    void run(async () => {
      const path = '/time-tracking/companies/' + company.id + '/me/work-days/' + day;
      setResult(await api<WorkDay>(path));
    }, 'Tagesauswertung geladen.', 'Bitte den Berliner Kalendertag prüfen.');
  }
  return <Panel titleId="own-work-day" title="Tagesauswertung" icon={CalendarClock} focusOnOpen
    caption={company.name + ' · Ortszeit Berlin'}
    actions={<ActionButton disabled={busy} onClick={back}>Zur Übersicht</ActionButton>}>
    <form className="own-time-form" onSubmit={submit}>
      <label>Kalendertag in Berlin<input type="date" min="2000-01-01" max="2199-12-31" value={day} required
        readOnly={busy} onChange={event => { clear(); setResult(undefined); setDay(event.currentTarget.value); }} /></label>
      <div className="org-actions"><button className="craft-action primary" type="submit" aria-disabled={busy}>Tag auswerten</button></div>
    </form>
    <p>Die Auswertung ändert weder Monatswerte noch ein Zeitkonto.</p>
    {result?.day === day && <WorkDayResult result={result} />}
  </Panel>;
}
