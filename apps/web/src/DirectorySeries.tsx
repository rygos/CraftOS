import { Hash } from 'lucide-react';
import { useState } from 'react';
import { Panel, Tag } from './design';
import type { CatalogControls } from './catalog';
import type { ProtectedApi } from './SignInPanel';

const path = '/catalog/number-series';
const maximum = 999999999999;
const names = { product: 'Artikelnummer', manufacturer: 'Herstellerkürzel', group: 'Gruppenkürzel' };
type Kind = keyof typeof names;
type Mode = 'manual' | 'automatic';
export type Series = {
  kind: Kind; revision: number; mode: Mode; pattern: string; digits: number;
  next: number; example: string | null; canChange: boolean;
};
export type CatalogNumbers = Record<Kind, Series>;
type Plan = { revision: number; currentNext: number; minimum: number; next: number; example: string | null };
export type CatalogContinuation = { kind: Kind; revision: number; currentNext: number; proposedNext: number };

export async function loadNumbers(api: ProtectedApi): Promise<CatalogNumbers> {
  const all = await api<Series[]>(path);
  if (!Array.isArray(all) || all.length !== 3 || all.some(row => !row)) throw 503;
  function get(kind: Kind) {
    const matches = all.filter(s => s.kind === kind);
    const row = matches[0];
    if (matches.length !== 1 || !['manual', 'automatic'].includes(row.mode) ||
        !Number.isSafeInteger(row.revision) || row.revision < 0 ||
        !Number.isSafeInteger(row.next) || row.next < 1 || row.next > maximum + 1 ||
        typeof row.canChange !== 'boolean' || typeof row.pattern !== 'string' || !row.pattern.includes('{NR}') ||
        !Number.isInteger(row.digits) || row.digits < 1 || row.digits > 12 ||
        (row.mode === 'automatic' && (row.revision === 0 || (row.next <= maximum && !row.example)))) throw 503;
    return row;
  }
  return { product: get('product'), manufacturer: get('manufacturer'), group: get('group') };
}

const counter = (value: number) => value > maximum ? 'Erschöpft' : String(value);
export const exhausted = (state: Series) => state.mode === 'automatic' && state.next > maximum;

export function NumberInput({ state, label }: { state: Series; label: string }) {
  if (state.mode === 'manual') return <label>{label}<input name="number" maxLength={48} required /></label>;
  return <div><strong>{label}</strong>
    <p>{exhausted(state) ? 'Nummernkreis erschöpft. Bitte die Vergabe prüfen.' :
      <>Automatische Vergabe beim Speichern. Unverbindliches Beispiel <strong>{state.example}</strong>.</>}</p>
  </div>;
}

export function ImportNumbers({ rows, committed }: { rows: CatalogContinuation[]; committed: boolean }) {
  return <section aria-label="Katalognummern nach der Übernahme">
    <p>Die Originalnummern bleiben erhalten. {committed ? 'Zähler bei der Übernahme' : 'Geplante Zähler nach der Übernahme'}</p>
    <dl className="crm-facts">
      {rows.map(row => <div key={row.kind}><dt>{names[row.kind]} · Stand {row.revision}</dt>
        <dd>{counter(row.currentNext)} → <strong>{counter(row.proposedNext)}</strong></dd></div>)}
    </dl>
  </section>;
}

type Controls = Pick<CatalogControls, 'busy' | 'run' | 'api'>;

export function DirectorySeries({ numbers, back, backLabel = 'Zur Artikelliste', ...controls }: Controls & {
  numbers: CatalogNumbers; back: () => void; backLabel?: string;
}) {
  const [values, setValues] = useState(numbers);
  const [editing, setEditing] = useState<Kind>();
  const { busy } = controls;
  if (editing) return <Settings {...controls} current={values[editing]} back={() => setEditing(undefined)}
    saved={row => { setValues({ ...values, [row.kind]: row }); setEditing(undefined); }} />;

  return <Panel titleId="catalog-numbers" title="Katalognummern" caption="Mandantenweit · alle Gesellschaften" icon={Hash}
    actions={<button className="craft-link" type="button" disabled={busy} onClick={back}>{backLabel}</button>} focusOnOpen>
    <p>Jeder Typ hat einen eigenen Zähler. Importierte Nummern bleiben erhalten.
      Hersteller- und Lieferantenartikelnummern, Barcodes und Varianten sind davon unabhängig.</p>
    <ul className="crm-stack">{Object.values(values).map(row => <li className="tenant-row" key={row.kind}>
      <div>
        <strong>{names[row.kind]}</strong> · {row.mode === 'automatic' ? 'Automatisch' : 'Manuell'}
        {row.revision > 0 && <>
          <p>Stand {row.revision} · Muster {row.pattern} · Mindeststellen {row.digits}</p>
          <p>Nächster sicherer Zähler <strong>{counter(row.next)}</strong>{row.example && <> · Beispiel {row.example}</>}</p>
        </>}
      </div>
      {row.canChange && <button className="craft-action" type="button" disabled={busy} onClick={() => setEditing(row.kind)}>
        {names[row.kind]} einstellen</button>}
    </li>)}</ul>
    {!values.product.canChange && <p>Nur der Mandanteninhaber mit Bearbeitungsrecht kann die Einstellungen ändern.</p>}
  </Panel>;
}

function Settings({ current, api, busy, run, back, saved }: Controls & {
  current: Series; back: () => void; saved: (value: Series) => void;
}) {
  const [mode, setMode] = useState<Mode>(current.mode);
  const [pattern, setPattern] = useState(current.pattern);
  const [digits, setDigits] = useState(String(current.digits));
  const [start, setStart] = useState('');
  const [reason, setReason] = useState('');
  const [plan, setPlan] = useState<Plan>();
  const [confirmed, setConfirmed] = useState(false);
  const target = path + '/' + current.kind;
  const first = start === '' ? null : Number(start);
  const body = { mode, pattern, digits: Number(digits), first, reason, revision: current.revision };
  const valid = pattern.length > 0 && Number.isInteger(body.digits) && body.digits >= 1 && body.digits <= 12 &&
    (first === null || Number.isSafeInteger(first) && first >= 1 && first <= maximum);

  function invalidate() {
    setPlan(undefined);
    setConfirmed(false);
  }
  const canSave = current.canChange && valid && plan && plan.revision === current.revision &&
    (first === null || first >= plan.minimum) && (mode === 'manual' || plan.next <= maximum) && !!reason.trim() && confirmed;
  return <Panel titleId="catalog-number-settings" title={names[current.kind] + ' einstellen'}
    caption="Mandantenweit · alle Gesellschaften" icon={Hash} focusOnOpen actions={<Tag>Stand {current.revision}</Tag>}>
    <p>Die Vorschau reserviert keine Nummer. Ein Wechsel zu manueller Vergabe behält den Zählerstand bei.</p>
    <form className="crm-stack" autoComplete="off" onSubmit={event => {
      event.preventDefault();
      if (busy || !canSave || !plan) return;
      void run(async () => {
        invalidate();
        saved(await api<Series>(target, 'PUT', {
          ...body, first: plan.next, expectedNext: plan.currentNext, confirmed: true
        }));
      }, 'Nummernkreis gespeichert.', 'Prüfen Sie das Muster und den nächsten Zähler.');
    }}>
      <label>Vergabemodus<select value={mode} disabled={busy} onChange={event => {
        invalidate(); setMode(event.target.value as Mode);
      }}><option value="manual">Manuell</option><option value="automatic">Automatisch</option></select></label>
      <label>Nummernformat<input required maxLength={40} disabled={busy} value={pattern}
        aria-describedby="catalog-number-help" onChange={event => { invalidate(); setPattern(event.target.value); }} /></label>
      <p className="crm-muted" id="catalog-number-help">{'Schreiben Sie {NR} genau einmal, zum Beispiel A-{NR} oder H/{NR}-D. Die fertige Nummer darf bis zu 48 Zeichen lang sein.'}</p>
      <div className="crm-fields">
        <label>Mindeststellen<input type="number" min={1} max={12} required disabled={busy} value={digits}
          onChange={event => { invalidate(); setDigits(event.target.value); }} /></label>
        <label>Gewünschter nächster Zähler<input type="number" min={1} max={maximum} disabled={busy} value={start}
          aria-describedby="catalog-next-help" onChange={event => { invalidate(); setStart(event.target.value); }} /></label>
      </div>
      <p className="crm-muted" id="catalog-next-help">Leer lassen, um die sichere Untergrenze aus Bestand und Zähler zu prüfen.</p>
      <label>Grund der Änderung<input maxLength={240} required disabled={busy} value={reason}
        onChange={event => { invalidate(); setReason(event.target.value); }} /></label>
      <div className="org-actions">
        <button type="button" className="craft-action" disabled={busy || !valid} onClick={() => {
          invalidate();
          void run(async () => setPlan(await api<Plan>(target + '/preview', 'POST', body)),
            'Zähler geprüft.', 'Prüfen Sie Nummernformat, Mindeststellen und Zähler.');
        }}>Sicheren Zähler prüfen</button>
        <button type="button" className="craft-link" disabled={busy} onClick={back}>Abbrechen</button>
      </div>
      {plan && <>
        <div role="status">
          <p>Sichere Untergrenze <strong>{counter(plan.minimum)}</strong>{plan.example && <> · Beispiel <strong>{plan.example}</strong></>}</p>
          {first !== null && first < plan.minimum &&
            <p>Der gewünschte Wert liegt darunter. Bitte erhöhen Sie den Wert oder leeren Sie das Feld und prüfen Sie erneut.</p>}
          {mode === 'automatic' && plan.next > maximum && <p>Für weitere Nummern ist nur die manuelle Vergabe möglich.</p>}
        </div>
        {(first === null || first >= plan.minimum) && (mode === 'manual' || plan.next <= maximum) &&
          <label className="permission-check"><input type="checkbox" checked={confirmed} disabled={busy}
            onChange={event => setConfirmed(event.target.checked)} />
            Ich bestätige den geprüften Zählerstand {counter(plan.next)} für den gesamten Mandanten.</label>}
      </>}
      <div><button className="craft-action primary" disabled={busy || !canSave}>Nummernkreis speichern</button></div>
    </form>
  </Panel>;
}
