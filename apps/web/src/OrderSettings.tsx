import { useState } from 'react';
import { Hash } from 'lucide-react';
import { Panel, Tag } from './design';
import { ContextHelp } from './ContextHelp';
import { when, type Company } from './sales';
import type { CrmControls } from './customers';

export type NumberSettings = {
  revision: number; mode: 'standard' | 'manual' | 'automatic'; pattern: string; digits: number;
  next: number; example: string | null; canChange: boolean; licensed: boolean;
  changedAt?: string | null; reason?: string | null;
};
type Preview = { minimum: number; next: number; example: string | null; canApply: boolean; digest: string };
const modes = { standard: 'Standard mit wahlweiser Eingabe', manual: 'Manuell', automatic: 'Automatisch' };
const maximum = 999999999999;
export const settingsPath = (company: string) => '/projects/companies/' + company + '/order-series';
export const projectSettingsPath = (company: string) => '/projects/companies/' + company + '/project-series';

export function OrderSettings({ api, busy, run, company, first, back, backLabel = 'Zu den Aufträgen', project = false, activeM36 }: CrmControls & {
  company: Company; first: NumberSettings; back: () => void; backLabel?: string; project?: boolean; activeM36?: boolean;
}) {
  const [settings, setSettings] = useState(first);
  const [mode, setMode] = useState(first.mode === 'manual' || first.next > maximum ? 'manual' : 'automatic');
  const [format, edit] = useState(first.pattern);
  const [digits, pad] = useState(String(first.digits));
  const [start, count] = useState(String(first.next));
  const [reason, setReason] = useState('');
  const [preview, show] = useState<Preview>();
  const [confirmed, confirm] = useState(false);
  const path = project ? projectSettingsPath(company.id) : settingsPath(company.id);
  const payload = { revision: settings.revision, mode, pattern: format, digits: Number(digits), first: Number(start), reason };
  const reset = () => { show(undefined); confirm(false); };
  const refresh = (row: NumberSettings) => {
    setSettings(row); setMode(row.mode === 'manual' || row.next > maximum ? 'manual' : 'automatic');
    edit(row.pattern); pad(String(row.digits)); count(String(row.next)); setReason(''); reset();
  };
  const year = new Date().getUTCFullYear();
  const licensed = settings.licensed === true && activeM36 !== false;
  const exhausted = settings.next > maximum;
  return <div className="crm-stack">
    <div><button className="craft-link" disabled={busy} onClick={back}>{backLabel}</button></div>
    <div className="work-pair">
      <Panel icon={Hash} titleId={project ? 'project-number-settings' : 'order-number-settings'}
        title={project ? 'Projektnummern' : 'Auftragsnummern'} caption={company.name} focusOnOpen
        actions={<Tag>{settings.revision ? 'Stand ' + settings.revision : 'Standard'}</Tag>}>
        <p><strong>{modes[settings.mode]}</strong> · {exhausted ? 'Automatischer Zähler ausgeschöpft' :
          settings.example ? <>Nächste freie Nummer <strong>{settings.example}</strong></> :
          <>Untergrenze für die Automatik <strong>{settings.next}</strong></>}</p>
        <div className="context-help-field-heading">
          <p>Bereits vergebene Nummern bleiben erhalten. Die Vorschau reserviert keine Nummer.</p>
          {project ? <ContextHelp topic="Projektnummern und eigener Nummernkreis"
            text="Projektnummern gelten je Gesellschaft und beginnen mit manueller Eingabe. Der Zähler bleibt auch bei einem Wechsel des Formats oder der Vergabeart erhalten. Änderungen erfordern die Gründungsmitgliedschaft, Kundenleserechte, Lese- und Bearbeitungsrechte für Projekte und aktives, lizenziertes M36." /> :
            <ContextHelp topic="Auftragsnummern und eigener Nummernkreis"
              text="Auftragsnummern gelten je Gesellschaft. Bei automatischer Anlage ohne eigenen Kreis vergibt CraftOS AU-Nummern. Im Standard ist die direkte Eingabe freiwillig. Im manuellen Modus ist eine Nummer auch bei der Angebotsübernahme erforderlich. Eigene Formate benötigen aktives und lizenziertes M36 sowie die bestehende Änderungsberechtigung. Wird M36 nach Einrichtung eines eigenen Kreises deaktiviert, können für diese Gesellschaft keine neuen Aufträge angelegt werden. Die Vorschau reserviert keine Nummer. Der Zähler läuft auch bei einem Format- oder Jahreswechsel weiter." />}
        </div>
        {licensed && settings.canChange === true ? <form className="crm-stack" autoComplete="off" onSubmit={event => {
          event.preventDefault();
          if (busy || !reason.trim()) return;
          if (!preview) {
            void run(async () => show(await api<Preview>(path + '/preview', 'POST', payload)),
              'Untergrenze geprüft.', 'Prüfen Sie das Muster, die Stellen und den Startwert.');
          } else if (preview.canApply && confirmed) {
            void run(async () => {
              reset();
              refresh(await api<NumberSettings>(path, 'PUT', { ...payload, preview: preview.digest, confirmed }));
            }, 'Nummernkreis gespeichert.', 'Prüfen Sie die Eingaben und laden Sie bei Änderungen den aktuellen Stand.');
          }
        }}>
          <label>Vergabemodus<select value={mode} disabled={busy} onChange={event => { reset(); setMode(event.target.value); }}>
            <option value="automatic" disabled={exhausted}>Automatisch</option><option value="manual">Manuell</option>
          </select></label>
          {mode === 'manual' && <p>{project ? 'Geben Sie bei der Anlage eine eindeutige Projektnummer ein.' :
            'Geben Sie beim Erfassen und bei jeder Angebotsübernahme eine eindeutige Auftragsnummer ein.'}
            Muster und Zähler sichern den späteren Wechsel zur Automatik ab.</p>}
          <label>Nummernformat<input name="pattern" required maxLength={40} aria-describedby="pattern-guide"
            disabled={busy} value={format} onChange={event => { reset(); edit(event.target.value); }} /></label>
          <div className="crm-fields">
            <label>Mindeststellen<input type="number" min={1} max={12} required value={digits} disabled={busy}
              onChange={event => { reset(); pad(event.target.value); }} /></label>
            {exhausted ? <p>Für die Automatik ist keine weitere Nummer verfügbar.</p> :
              <label>Nächster Zähler<input type="number" min={1} max={mode === 'manual' ? maximum + 1 : maximum}
                required value={start} disabled={busy}
                onChange={event => { reset(); count(event.target.value); }} /></label>}
          </div>
          <label>Grund der Änderung<input name="reason" maxLength={240} required value={reason} disabled={busy}
            onChange={event => { reset(); setReason(event.target.value); }} /></label>
          {preview && <section aria-label={project ? 'Geprüfte Projektnummern' : 'Geprüfte Auftragsnummern'} className="crm-stack">
            <div role="status">
              <p>Sichere Untergrenze <strong>{preview.minimum > maximum ? 'Ausgeschöpft' : preview.minimum}</strong></p>
              {preview.example && <p>Beispiel mit Ihren Angaben · <strong>{preview.example}</strong></p>}
            </div>
            {!preview.canApply && <p>Der gewünschte Start liegt außerhalb des sicheren Bereichs.</p>}
            {!preview.canApply && (preview.minimum <= maximum || mode === 'manual') &&
              <button type="button" className="craft-action" disabled={busy}
                onClick={() => { reset(); count(String(preview.minimum)); }}>Sichere Untergrenze übernehmen</button>}
            {preview.canApply && <label className="quote-check">
              <input type="checkbox" checked={confirmed} onChange={event => confirm(event.target.checked)} disabled={busy} />
              Ich habe Altbestand, Vergabemodus und Startwert für {company.name} geprüft.
            </label>}
          </section>}
          <div className="org-actions">
            {!preview ? <button type="submit" className="craft-action primary" disabled={busy || !reason.trim() ||
              (exhausted && mode !== 'manual')}>Sicheren Zähler prüfen</button> :
              <button type="submit" className="craft-action primary" disabled={busy || !preview.canApply || !confirmed}>
                Nummernkreis speichern</button>}
            <button type="button" className="craft-link" disabled={busy} onClick={() => {
              void run(async () => refresh(await api<NumberSettings>(path)), 'Nummernkreis neu geladen.');
            }}>Aktuellen Stand neu laden</button>
          </div>
        </form> : <p>{licensed ? 'Für Änderungen fehlt die Berechtigung.' :
          'Eigene Nummernkreise benötigen die aktive Unternehmenskonfiguration M36.'}</p>}
      </Panel>
      <Panel titleId="order-number-guide" title="Format und Geltung">
        <p id="pattern-guide">{'Verwenden Sie {NR} genau einmal. Für das Jahr gibt es {JJJJ} oder {JJ}, für den Monat {MM}.'}</p>
        <p>{'Mit BW-{JJJJ}-{NR}, vier Stellen und Zähler 75 ergibt sich BW-' + year + '-0075.'}</p>
        <p>Erlaubt sind A bis Z, Ziffern, Punkt, Bindestrich und Unterstrich. Mit dem längsten Zähler sind maximal 32 Zeichen möglich.</p>
        <p>Der Zähler läuft innerhalb der Gesellschaft auch nach einem Präfix- oder Jahreswechsel weiter. Maßgeblich ist UTC.
          Nach einer Übernahme prüft die Vorschau die vorhandenen Nummern im alten und im neuen Muster.</p>
        {settings.changedAt && <p>Zuletzt geändert am {when(settings.changedAt)}{settings.reason && <> · {settings.reason}</>}</p>}
      </Panel>
    </div>
  </div>;
}
