import { useState } from 'react';
import { Hash } from 'lucide-react';
import { Panel, Tag } from './design';
import { ContextHelp } from './ContextHelp';
import type { CrmControls } from './customers';

export type CrmNumberKind = 'customer' | 'property';
export type CrmSeriesView = {
  kind: CrmNumberKind; revision: number; mode: 'manual' | 'automatic'; pattern: string;
  digits: number; next: number; example: string | null; canChange: boolean;
};
export type CrmSeriesContinuation = {
  revision: number; mode: 'manual' | 'automatic'; pattern: string; digits: number;
  currentNext: number; proposedNext: number;
};
type Preview = { revision: number; minimum: number; next: number; example: string | null };
const maximum = 999999999999;
export const crmSeriesPath = (kind: CrmNumberKind) => '/crm/number-series/' + kind;
export const crmSeriesTitle = (kind: CrmNumberKind) => kind === 'customer' ? 'Kundennummernkreis' : 'Objektnummernkreis';

export function CrmSeriesSettings({ first, api, busy, run, back }: CrmControls & {
  readonly first: CrmSeriesView; readonly back: () => void;
}) {
  const [settings, setSettings] = useState(first);
  const [mode, setMode] = useState(first.mode);
  const [pattern, setPattern] = useState(first.pattern);
  const [digits, setDigits] = useState(String(first.digits));
  const [start, setStart] = useState(first.mode === 'automatic' && first.next <= maximum ? String(first.next) : '');
  const [reason, setReason] = useState('');
  const [plan, setPlan] = useState<{ value: Preview; input: string }>();
  const firstNumber = start === '' ? null : Number(start);
  const valid = pattern.length > 0 && pattern.length <= 40 && Number.isInteger(Number(digits)) && Number(digits) >= 1 && Number(digits) <= 12 &&
    (firstNumber === null || Number.isSafeInteger(firstNumber) && firstNumber >= 1 && firstNumber <= maximum);
  const payload = { revision: settings.revision, mode, pattern, digits: Number(digits), first: firstNumber, reason };
  const fingerprint = JSON.stringify(payload);
  const currentPlan = plan?.input === fingerprint && plan.value.revision === settings.revision ? plan.value : undefined;
  const canSave = settings.canChange && valid && currentPlan && reason.trim() &&
    (mode === 'manual' && firstNumber === null || firstNumber !== null && firstNumber >= currentPlan.minimum) &&
    (mode === 'manual' || currentPlan.next <= maximum);
  const path = crmSeriesPath(settings.kind);
  const update = (row: CrmSeriesView) => {
    setSettings(row); setMode(row.mode); setPattern(row.pattern); setDigits(String(row.digits));
    setStart(row.mode === 'automatic' && row.next <= maximum ? String(row.next) : '');
    setReason(''); setPlan(undefined);
  };
  return <div className="crm-stack">
    <div><button type="button" className="craft-link" disabled={busy} onClick={back}>Zur Nummernkreisübersicht</button></div>
    <Panel icon={Hash} titleId="crm-number-settings" title={crmSeriesTitle(settings.kind)} caption="Mandantenweit · alle Gesellschaften" focusOnOpen
      actions={<Tag>{settings.revision ? 'Stand ' + settings.revision : 'Standard'}</Tag>}>
      <div className="context-help-field-heading">
        <p>Aktueller Modus: <strong>{settings.mode === 'automatic' ? 'Automatisch' : 'Manuell'}</strong>.</p>
        <ContextHelp topic="Geltungsbereich der CRM-Nummernkreise" text="Kunden und Objekte haben getrennte Nummernkreise. Jeder Kreis gilt für alle Gesellschaften dieses Mandanten, auch wenn Sie ihn über eine einzelne Gesellschaft öffnen. Aufträge, interne Rechenbelege und Rechnungen haben eigene Regeln." />
      </div>
      {settings.revision > 0 && <p>Nächster sicherer Zähler: <strong>{settings.next > maximum ? 'Erschöpft' : settings.next}</strong>
        {settings.example && <> · Beispiel: {settings.example}</>}</p>}
      <p>Bereits vergebene und importierte Nummern bleiben geschützt. Eine Vorschau reserviert keine Nummer.
        Automatisch zugewiesene Nummern können später nicht geändert werden.</p>
      {settings.canChange ? <form className="crm-stack" autoComplete="off" onSubmit={event => {
        event.preventDefault();
        if (!canSave) return;
        void run(async () => update(await api<CrmSeriesView>(path, 'PUT', payload)),
          'CRM-Nummernkreis gespeichert.', 'Prüfen Sie Format, sicheren Zählerstand und Stand der Vorschau.');
      }}>
        <label>Vergabemodus<select value={mode} disabled={busy} onChange={event => { setMode(event.target.value as CrmSeriesView['mode']); setPlan(undefined); }}>
          <option value="manual">Manuell</option><option value="automatic">Automatisch</option>
        </select></label>
        <label>Nummernformat<input name="crm-pattern" required maxLength={40} value={pattern} aria-describedby="crm-pattern-help"
          disabled={busy} onChange={event => { setPattern(event.target.value); setPlan(undefined); }} /></label>
        <p id="crm-pattern-help">{'Präfix und optionales Suffix, {NR} genau einmal; z. B. KD-{NR}. Bis zu 32 Zeichen, kein Jahresreset.'}</p>
        <div className="crm-fields">
          <label>Mindeststellen<input type="number" min={1} max={12} required value={digits} disabled={busy}
            onChange={event => { setDigits(event.target.value); setPlan(undefined); }} /></label>
          <div className="context-help-field-heading">
            <label>Gewünschter nächster Zähler<input type="number" min={1} max={maximum} value={start} disabled={busy}
              onChange={event => { setStart(event.target.value); setPlan(undefined); }} />
              <small>Bei manuell optional. Automatisch braucht einen ausdrücklich gewählten sicheren Stand.</small></label>
            <ContextHelp topic="Sicherer nächster CRM-Zähler" text="Die Untergrenze berücksichtigt bestehende, archivierte, reservierte und importierte Nummern. Bei manueller Vergabe ist der Startwert optional; bei Automatik wählen Sie ihn bewusst. Die Vorschau reserviert keine Nummer. Übernehmen Sie die Untergrenze oder ändern Sie Eingaben, prüfen Sie erneut, bevor Sie speichern. Automatische Nummern werden erst beim Anlegen eines Kunden oder Objekts zugeteilt." />
          </div>
        </div>
        <label>Grund der Änderung<input name="crm-reason" maxLength={240} required value={reason} disabled={busy}
          onChange={event => { setReason(event.target.value); setPlan(undefined); }} /></label>
        <button type="button" className="craft-action" disabled={busy || !valid} onClick={() => {
          setPlan(undefined); void run(async () => setPlan({ value: await api<Preview>(path + '/preview', 'POST', payload), input: fingerprint }),
            'Sichere Vorschau geladen.', 'Prüfen Sie das Nummernformat und die Stellen.');
        }}>Sicheren Zähler prüfen</button>
        {currentPlan && <section aria-label="Sichere Nummernkreisvorschau">
          <div role="status"><p>Untergrenze aus bestehenden, historischen und importierten Nummern: <strong>{currentPlan.minimum > maximum ? 'Erschöpft' : currentPlan.minimum}</strong>.</p>
          {currentPlan.example && <p>Beispiel: <strong>{currentPlan.example}</strong></p>}</div>
          {currentPlan.minimum <= maximum && (firstNumber === null || firstNumber < currentPlan.minimum) &&
            <button type="button" className="craft-action" disabled={busy} onClick={() => {
              setStart(String(currentPlan.minimum)); setPlan(undefined);
            }}>Sichere Untergrenze übernehmen</button>}
          <p>Eine Änderung der Eingaben benötigt eine neue Vorschau.</p>
        </section>}
        <div><button type="submit" className="craft-action primary" disabled={busy || !canSave}>CRM-Nummernkreis speichern</button></div>
      </form> : <p>Für Änderungen fehlt die bestehende Fachberechtigung oder die Mandanteninhaberschaft.</p>}
    </Panel>
  </div>;
}
