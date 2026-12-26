import { useRef, useState } from 'react';
import type { CrmControls } from './customers';
import { projectSettingsPath, type NumberSettings } from './OrderSettings';

type Selection = { company: string; settings: NumberSettings };

export function useProjectEntry(api: CrmControls['api'], run: CrmControls['run']) {
  const [choice, select] = useState<Selection>();
  const [company, setCompany] = useState('');
  const pending = useRef(0);
  function load(id: string) {
    const version = ++pending.current;
    setCompany(id);
    select(undefined);
    if (id) void run(async () => {
      const settings = await api<NumberSettings>(projectSettingsPath(id));
      if (version === pending.current) select({ company: id, settings });
    }, 'Projektvergabe geladen.');
  }
  const ready = !!choice && (choice.settings.mode === 'manual' || !!choice.settings.example);
  return { choice, company, ready, load };
}

export function projectInput(choice: Selection, name: string, number: string, requestId: string) {
  return { companyId: choice.company, name, requestId, seriesRevision: choice.settings.revision,
    ...(choice.settings.mode === 'manual' ? { number } : {}) };
}

type EntryProps = { entry: ReturnType<typeof useProjectEntry>; busy: boolean };

export function ProjectNumberEntry(props: EntryProps) {
  return props.entry.company ? <CompanyEntry key={props.entry.company} {...props} /> : null;
}

function CompanyEntry({ entry, busy }: EntryProps) {
  const [manual, setManual] = useState('');
  const settings = entry.choice?.settings;
  return <div className="crm-stack">
    {settings?.mode === 'manual' ?
      <label>Projektnummer<input maxLength={32} name="number" required disabled={busy} value={manual}
        onChange={event => setManual(event.target.value)}
        pattern="[A-Za-z0-9][A-Za-z0-9_.\-]{0,31}" placeholder="z. B. P-104" /></label> :
      settings && <p role="status">{settings.example ?
        <>Die Projektnummer wird beim Speichern vergeben. Beispiel <strong>{settings.example}</strong>.</> :
        settings.licensed ? 'Der automatische Projektzähler ist ausgeschöpft.' :
          'Für die automatische Projektvergabe muss M36 aktiv sein.'}</p>}
    <button className="craft-link" type="button" disabled={busy} onClick={() => entry.load(entry.company)}>
      Projektvergabe neu laden
    </button>
  </div>;
}
