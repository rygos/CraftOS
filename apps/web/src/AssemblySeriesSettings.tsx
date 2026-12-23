import { useEffect, useRef, useState } from 'react';
import { Hash } from 'lucide-react';
import { Panel, Tag } from './design';
import type { CrmControls } from './customers';

export const assemblySeriesPath = '/catalog/number-series/assembly';
const maximum = 999999999999;
const exhausted = maximum + 1;
export type AssemblySeriesView = {
  kind: 'assembly'; revision: number; mode: 'manual' | 'automatic';
  pattern: string | null; digits: number | null; next: number | null;
  example: string | null; canChange: boolean;
};
export type AssemblySeriesPreview = { revision: number; minimum: number; next: number; example: string | null; token: string };
export type AssemblySeriesDraft = { mode: AssemblySeriesView['mode']; pattern: string; digits: string; first: string; reason: string };
type Intent = { revision: number; mode: AssemblySeriesDraft['mode']; pattern: string; digits: number; first: number | null; reason: string };
type Plan = { input: string; value: AssemblySeriesPreview };
const integer = (value: number, min: number, max: number) => Number.isSafeInteger(value) && value >= min && value <= max;
const numeric = (value: string, min: number, max: number) =>
  /^[0-9]+$/.test(value) && integer(Number(value), min, max);
const modeValid = (value: unknown) => value === 'manual' || value === 'automatic';
const exampleValid = (value: unknown) => value === null ||
  typeof value === 'string' && /^[A-Z0-9][A-Z0-9._/-]{0,47}$/.test(value);

export function validAssemblySeries(view: AssemblySeriesView | undefined): view is AssemblySeriesView {
  if (!view || view.kind !== 'assembly' || !integer(view.revision, 0, Number.MAX_SAFE_INTEGER) ||
    !modeValid(view.mode) || typeof view.canChange !== 'boolean') return false;
  if (!view.canChange) return view.pattern === null && view.digits === null && view.next === null && view.example === null;
  return typeof view.pattern === 'string' && view.pattern.length > 0 && view.pattern.length <= 40 &&
    view.digits !== null && integer(view.digits, 1, 12) && view.next !== null && integer(view.next, 1, exhausted) &&
    exampleValid(view.example) && (view.mode === 'manual' || view.next === exhausted ? view.example === null : view.example !== null);
}

export function assemblyIntent(view: AssemblySeriesView | undefined, draft: AssemblySeriesDraft | undefined): Intent | undefined {
  if (!validAssemblySeries(view) || !view.canChange || !draft || !modeValid(draft.mode) ||
    !numeric(draft.digits, 1, 12) || draft.reason.length > 240 || !draft.reason.trim()) return;
  // Only obvious format input mistakes are rejected locally. The server
  // independently validates the exact catalog grammar and protected history.
  const pattern = draft.pattern.toUpperCase();
  if (draft.pattern.length > 40 || !/^[A-Za-z0-9._/{}-]+$/.test(draft.pattern) ||
      pattern.split('{NR}').length !== 2 ||
      !/^[A-Z0-9][A-Z0-9._/-]{0,47}$/.test(pattern.replace('{NR}', String(maximum)))) return;
  if (draft.first !== '' && !numeric(draft.first, 1, maximum)) return;
  const first = draft.first === '' ? null : Number(draft.first);
  if (first !== null && first < view.next!) return;
  return { revision: view.revision, mode: draft.mode, pattern: draft.pattern, digits: Number(draft.digits), first, reason: draft.reason };
}

export function assemblyCommit(intent: Intent | undefined, plan: Plan | undefined) {
  if (!intent || !plan || plan.input !== JSON.stringify(intent)) return;
  const row = plan.value;
  if (row.revision !== intent.revision || !integer(row.minimum, 1, exhausted) ||
    !integer(row.next, row.minimum, exhausted) || !/^[A-F0-9]{64}$/.test(row.token) ||
    !exampleValid(row.example) || row.next < (intent.first ?? 1) ||
    (intent.mode === 'automatic' && (row.next > maximum || row.example === null)) ||
    (intent.mode === 'manual' && row.example !== null)) return;
  return { ...intent, previewToken: row.token };
}

// The protected API reports 401/403 as numeric status. A stale completion
// must not clear a different current view, but still goes through normal auth handling.
export function assemblyFailureDisposition(current: boolean, reason: unknown) {
  const denied = reason === 401 || reason === 403;
  return { clearOwner: current && denied, reportGlobal: current || denied };
}

const draftFrom = (view: AssemblySeriesView): AssemblySeriesDraft | undefined =>
  view.canChange && view.pattern !== null && view.digits !== null ? {
    mode: view.mode, pattern: view.pattern, digits: String(view.digits), first: '', reason: ''
  } : undefined;

// Standalone, not registered: the integrating parent must remount it on
// tenant/account/access revision changes and supply the existing scoped API.
export function AssemblySeriesSettings({ first, api, busy, run, back }: Pick<CrmControls, 'api' | 'busy' | 'run'> & {
  readonly first?: AssemblySeriesView; readonly back: () => void;
}) {
  const [settings, setSettings] = useState(validAssemblySeries(first) ? first : undefined);
  const [draft, setDraft] = useState(validAssemblySeries(first) ? draftFrom(first) : undefined);
  const [plan, setPlan] = useState<Plan>();
  const [pending, setPending] = useState(false);
  const [notice, setNotice] = useState('');
  const generation = useRef(0);
  const active = useRef(false);
  useEffect(() => () => { generation.current++; active.current = false; }, []);
  const locked = busy || pending;
  const intent = assemblyIntent(settings, draft);
  const token = assemblyCommit(intent, plan);
  const currentPlan = intent && plan && plan.input === JSON.stringify(intent) ? plan.value : undefined;
  function apply(row: AssemblySeriesView) {
    if (!validAssemblySeries(row)) throw Error('Ungültiger Nummernkreisstand.');
    setSettings(row); setDraft(draftFrom(row)); setPlan(undefined);
  }
  function change(field: Partial<AssemblySeriesDraft>) {
    if (busy || active.current) return;
    generation.current++;
    setDraft(old => old && ({ ...old, ...field }));
    setPlan(undefined); setNotice('');
  }
  function execute(action: (current: () => boolean) => Promise<void>, success: string, failed: string) {
    if (busy || active.current) return;
    active.current = true;
    const id = ++generation.current;
    const current = () => generation.current === id;
    setPending(true); setNotice(''); setPlan(undefined);
    void run(async () => {
      try { await action(current); }
      catch (reason) {
        const disposition = assemblyFailureDisposition(current(), reason);
        if (disposition.clearOwner) {
          setSettings(undefined); setDraft(undefined); setPlan(undefined);
        }
        if (current()) setNotice(failed);
        if (disposition.reportGlobal) throw reason;
      } finally {
        if (current()) { active.current = false; setPending(false); }
      }
    }, success, failed);
  }
  function load() {
    // No stale authority or guessed default while the real GET is pending.
    execute(async current => {
      if (current()) { setSettings(undefined); setDraft(undefined); }
      const result = await api<AssemblySeriesView>(assemblySeriesPath);
      if (current()) apply(result);
    }, 'Nummernkreis geladen.', 'Der aktuelle Stand konnte nicht geladen werden. Bitte erneut laden.');
  }
  function preview() {
    if (!intent || !settings?.canChange) return;
    execute(async current => {
      const row = await api<AssemblySeriesPreview>(assemblySeriesPath + '/preview', 'POST',
        { ...intent, previewToken: null });
      if (!current()) return;
      if (row.revision !== intent.revision || !integer(row.minimum, 1, exhausted) ||
        !integer(row.next, row.minimum, exhausted) || !/^[A-F0-9]{64}$/.test(row.token) ||
        !exampleValid(row.example) || row.next < (intent.first ?? 1) ||
        (intent.mode === 'manual' && row.example !== null) ||
        (intent.mode === 'automatic' && (row.next === exhausted ? row.example !== null : row.example === null)))
        throw Error('Ungültige Nummernkreisvorschau.');
      setPlan({ input: JSON.stringify(intent), value: row });
    }, 'Sichere Vorschau geladen.', 'Vorschau nicht möglich. Prüfen Sie die Eingaben oder laden Sie den aktuellen Stand.');
  }
  function save() {
    if (!token || !settings?.canChange) return;
    execute(async current => {
      // A transport failure could follow a committed edition. Never reuse
      // its token or continue editing the old revision: reload first.
      if (current()) { setSettings(undefined); setDraft(undefined); }
      const row = await api<AssemblySeriesView>(assemblySeriesPath, 'PUT', token);
      if (current()) {
        if (!row.canChange || row.revision !== token.revision + 1 || row.mode !== token.mode)
          throw Error('Unerwarteter Nummernkreisstand.');
        apply(row);
      }
    }, 'Nummernkreis gespeichert.', 'Speichern nicht bestätigt. Bitte aktuellen Stand laden; eine Änderung könnte bereits gespeichert sein.');
  }
  function leave() { generation.current++; active.current = false; back(); }
  return <div className="crm-stack">
    <div><button type="button" className="craft-link" onClick={leave}>Zur Nummernkreisübersicht</button></div>
    <Panel titleId="assembly-series-settings" title="Baugruppennummernkreis" icon={Hash}
      caption="Mandantenweit · Stücklisten, Leistungspakete und Leistungen" focusOnOpen
      actions={settings && <Tag>{settings.revision === 0 ? 'Standard' : 'Stand ' + settings.revision}</Tag>}>
      <p>Vergebene Nummern und frühere Stände bleiben geschützt. Eine Vorschau reserviert keine Nummer.</p>
      {notice && <p role="alert">{notice}</p>}
      {pending && <p role="status">Nummernkreis wird verarbeitet …</p>}
      <div><button type="button" className="craft-action" disabled={locked} onClick={load}>
        {settings ? 'Aktuellen Stand neu laden' : 'Aktuellen Stand laden'}</button></div>
      {!settings ? <p>Ohne bestätigten aktuellen Stand ist keine Änderung möglich.</p> : <>
        <p>Aktueller Modus: <strong>{settings.mode === 'manual' ? 'Manuell' : 'Automatisch'}</strong>.</p>
        {!settings.canChange ? <p>Nur der Mandantenersteller kann den Nummernkreis ändern.</p> : <>
          <p>Aktueller Zählerstand: <strong>{settings.next === exhausted ? 'Erschöpft' : settings.next}</strong>
            {settings.example && <> · Beispiel: {settings.example}</>}</p>
          {draft && <form className="crm-stack" autoComplete="off" onSubmit={event => { event.preventDefault(); save(); }}>
            <label>Vergabemodus<select disabled={locked} value={draft.mode} onChange={event => change({ mode: event.target.value as AssemblySeriesDraft['mode'] })}>
              <option value="manual">Manuell</option><option value="automatic">Automatisch</option>
            </select></label>
            <label>Nummernformat<input required maxLength={40} disabled={locked} value={draft.pattern}
              aria-describedby="assembly-series-pattern-help" onChange={event => change({ pattern: event.target.value })} /></label>
            <p id="assembly-series-pattern-help">{'Genau ein {NR}, z. B. BG/{NR}. Der Zähler wird nie zurückgesetzt.'}</p>
            <label>Mindeststellen<input required inputMode="numeric" disabled={locked} value={draft.digits}
              maxLength={2} onChange={event => change({ digits: event.target.value })} /></label>
            <label>Gewünschter nächster Zähler<input inputMode="numeric" maxLength={12} disabled={locked} value={draft.first}
              onChange={event => change({ first: event.target.value })} aria-describedby="assembly-series-floor-help" /></label>
            <p id="assembly-series-floor-help">Leer lässt den Server den geschützten Zählerstand beibehalten oder erhöhen. Kein Zurücksetzen.</p>
            <label>Grund der Änderung<input required maxLength={240} disabled={locked} value={draft.reason}
              onChange={event => change({ reason: event.target.value })} /></label>
            <div><button type="button" className="craft-action" disabled={locked || !intent} onClick={preview}>Sicheren Zähler prüfen</button></div>
            {currentPlan && <section aria-label="Sichere Nummernkreisvorschau">
              <div role="status"><p>Historisch gesicherte Untergrenze: <strong>{currentPlan.minimum === exhausted ? 'Erschöpft' : currentPlan.minimum}</strong>.</p>
                <p>Vorgeschlagener Stand: <strong>{currentPlan.next === exhausted ? 'Erschöpft' : currentPlan.next}</strong>.</p>
                {currentPlan.example && <p>Beispiel: <strong>{currentPlan.example}</strong></p>}
                {draft.mode === 'automatic' && currentPlan.next === exhausted && <p>Keine automatische Vergabe mehr möglich.</p>}
              </div><p>Jede Änderung benötigt eine neue Vorschau.</p>
            </section>}
            <div><button type="submit" className="craft-action primary" disabled={locked || !token}>Baugruppennummernkreis speichern</button></div>
          </form>}
        </>}
      </>}
    </Panel>
  </div>;
}
