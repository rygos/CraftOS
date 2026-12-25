import { useState } from 'react';
import { Hash } from 'lucide-react';
import { Panel, Tag } from './design';
import { ContextHelp } from './ContextHelp';
import { field, when, type Company } from './sales';
import type { CrmControls } from './customers';

export type NumberSettings = {
  revision: number; pattern: string; digits: number; next: number; example: string; canChange: boolean;
  licensed: boolean; changedAt: string | null; reason: string | null;
};
export const settingsPath = (company: string) => '/projects/companies/' + company + '/order-series';

export function OrderSettings({ api, busy, run, company, first, back, backLabel = 'Zu den Aufträgen' }: CrmControls & {
  company: Company; first: NumberSettings; back: () => void; backLabel?: string;
}) {
  const [settings, setSettings] = useState(first);
  const [format, edit] = useState(first.pattern);
  const [digits, pad] = useState(String(first.digits));
  const [start, count] = useState(String(first.next));
  const now = new Date();
  const year = String(now.getUTCFullYear());
  const current = format.trim().toUpperCase().replace('{JJJJ}', year).replace('{JJ}', year.slice(-2))
    .replace('{MM}', String(now.getUTCMonth() + 1).padStart(2, '0'))
    .replace('{NR}', start.padStart(Math.max(0, Math.min(Number(digits), 12)), '0'));
  return <div className="crm-stack">
    <div><button className="craft-link" disabled={busy} onClick={back}>{backLabel}</button></div>
    <div className="work-pair">
      <Panel icon={Hash} titleId="order-number-settings" title="Auftragsnummern" caption={company.name} focusOnOpen
        actions={<Tag>{settings.revision ? 'Stand ' + settings.revision : 'Standard'}</Tag>}>
        <div className="context-help-field-heading">
          <p>Die nächste freie Nummer ist <strong>{settings.example}</strong>. Bereits vergebene Nummern bleiben erhalten.</p>
          <ContextHelp topic="Auftragsnummern und eigener Nummernkreis" text="Auftragsnummern gelten je Gesellschaft. Bei automatischer Anlage ohne eigenen Kreis vergibt CraftOS AU-Nummern. Eine neue manuelle Auftragsnummer in der Kundenakte ist nur vor der ersten eigenen Konfiguration möglich. Eigene Formate benötigen aktives und lizenziertes M36 sowie die bestehende Änderungsberechtigung. Wird M36 nach Einrichtung eines eigenen Kreises deaktiviert, können für diese Gesellschaft keine neuen Aufträge angelegt werden; CraftOS wechselt nicht still zum Standard. Die Vorschau reserviert keine Nummer; der Zähler läuft auch bei einem Format- oder Jahreswechsel weiter." />
        </div>
        {settings.canChange ? <form key={settings.revision} className="crm-stack" autoComplete="off" onSubmit={event => {
          event.preventDefault();
          const reason = field(new FormData(event.currentTarget), 'reason');
          void run(async () => {
            const row = await api<NumberSettings>(settingsPath(company.id), 'PUT', {
              revision: settings.revision, pattern: format, digits: Number(digits), first: Number(start), reason
            });
            setSettings(row); edit(row.pattern); pad(String(row.digits)); count(String(row.next));
          }, 'Nummernkreis gespeichert.', 'Das Format benötigt genau einen Platzhalter {NR}. Prüfen Sie auch die Länge.');
        }}>
          <label>Nummernformat<input name="pattern" required maxLength={40} aria-describedby="pattern-guide"
            value={format} onChange={event => edit(event.target.value)} /></label>
          <div className="crm-fields">
            <label>Mindeststellen<input type="number" min={1} max={12} required value={digits} onChange={event => pad(event.target.value)} /></label>
            <label>Nächster Zähler<input type="number" min={settings.next} max={999999999999} required value={start}
              onChange={event => count(event.target.value)} /></label>
          </div>
          <label>Grund der Änderung<input name="reason" maxLength={240} required /></label>
          <p>Beispiel mit Ihren Angaben · <strong>{current}</strong></p>
          <div><button className="craft-action primary" disabled={busy}>Nummernkreis speichern</button></div>
        </form> : <p>{settings.licensed ? 'Für Änderungen fehlt die Berechtigung.' :
          'Eigene Nummernkreise benötigen die aktive Unternehmenskonfiguration M36.'}</p>}
      </Panel>
      <Panel titleId="order-number-guide" title="Format und Geltung">
        <p id="pattern-guide">{'Verwenden Sie {NR} genau einmal. Für das Jahr gibt es {JJJJ} oder {JJ}, für den Monat {MM}.'}</p>
        <p>{'Zum Beispiel ergibt BW-{JJJJ}-{NR} mit vier Stellen und Zähler 75 die Nummer BW-' + year + '-0075.'}</p>
        <p>Erlaubt sind A bis Z, Ziffern, Punkt, Bindestrich und Unterstrich. Mit dem längsten Zähler sind maximal 32 Zeichen möglich.</p>
        <p>Der Zähler läuft für diese Gesellschaft auch beim Jahreswechsel weiter. Das Datum gilt in UTC. Nur das Speichern eines Auftrags vergibt seine Nummer.</p>
        {settings.changedAt && <p>Zuletzt geändert am {when(settings.changedAt)} · {settings.reason}</p>}
      </Panel>
    </div>
  </div>;
}
