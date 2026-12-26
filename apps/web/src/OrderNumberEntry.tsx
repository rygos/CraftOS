import { useRef, useState } from 'react';
import type { CrmControls } from './customers';
import { settingsPath, type NumberSettings } from './OrderSettings';
import { field } from './sales';

type Choice = { company: string; settings: NumberSettings };

export function useOrderEntry(api: CrmControls['api'], run: CrmControls['run']) {
  const [choice, select] = useState<Choice>();
  const version = useRef(0);
  function load(company: string) {
    const current = ++version.current;
    select(undefined);
    if (company) void run(async () => {
      const settings = await api<NumberSettings>(settingsPath(company));
      if (version.current === current) select({ company, settings });
    }, 'Vergabemodus geladen.');
  }
  return { choice, load, ready: !!choice && canIssue(choice.settings) };
}

function canIssue(settings: NumberSettings) {
  return (settings.licensed || settings.revision === 0) && (settings.mode !== 'automatic' || !!settings.example);
}

export function orderInput(choice: Choice, data: FormData, title: string, requestId: string) {
  const number = field(data, 'number');
  return { companyId: choice.company, title, seriesRevision: choice.settings.revision,
    ...(number ? { number } : { requestId }) };
}

export function OrderNumberEntry({ choice, busy }: { choice?: Choice; busy: boolean }) {
  if (!choice) return null;
  const { settings } = choice;
  if (!canIssue(settings)) return <p role="status">{settings.licensed
    ? 'Der automatische Nummernkreis ist ausgeschöpft. Bitte prüfen Sie die Einstellungen.'
    : 'Für diesen Nummernkreis muss M36 aktiv sein.'}</p>;
  if (settings.mode === 'automatic') return <p role="status">Die Auftragsnummer wird beim Speichern vergeben.
    Nächste freie Nummer <strong>{settings.example}</strong>.</p>;
  const manual = settings.mode === 'manual' || !settings.example;
  return <div key={choice.company}>
    <label>Auftragsnummer<input name="number" maxLength={32} required={manual} disabled={busy}
      pattern={orderPattern} placeholder={manual ? 'z. B. AU-104' : 'Automatisch'} aria-describedby="order-number-tip" /></label>
    <p id="order-number-tip">{manual ? 'Geben Sie eine eindeutige Nummer für diese Gesellschaft ein.' :
      'Für die nächste freie Nummer lassen Sie das Feld leer.'}</p>
  </div>;
}

export const orderPattern = '[A-Za-z0-9][A-Za-z0-9_.\\-]{0,31}';
