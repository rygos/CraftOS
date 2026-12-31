import { CircleCheck, ListChecks } from 'lucide-react';
import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Panel } from './design';
import { ContextHelp } from './ContextHelp';
import type { ProtectedApi } from './SignInPanel';

type Step = 'company' | 'branch' | 'review' | 'completed' | 'existing';
export type SetupPage = {
  step: Step; flowId: string | null; version: number; name: string | null; legalForm: string | null;
  seat: string | null; branchName: string | null; branchCode: string | null; enableNumbering: boolean;
  canEnableNumbering: boolean; companyId: string | null;
};
type Props = {
  readonly view: SetupPage; readonly busy: boolean; readonly api: ProtectedApi;
  readonly setView: (data: SetupPage) => void; readonly open: (id: string | null) => void; readonly leave: () => void;
  readonly run: (fn: () => Promise<void>, success: string, invalid: string) => Promise<void>;
};

const stages = [['company', 'Gesellschaft'], ['branch', 'Niederlassung'], ['review', 'Prüfung']];

export function SetupWizard({ view, setView, busy, api, open, leave, run }: Props) {
  const [edit, setEdit] = useState<'company' | 'branch'>();
  const step = edit ?? view.step;
  const panel = useRef<HTMLDivElement>(null);
  useEffect(() => {
    panel.current?.focus();
  }, [step, view]);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const fields = new FormData(event.currentTarget);
    const data = Object.fromEntries(fields);
    const body = { flowId: view.flowId, version: view.version, ...data,
      ...(step === 'branch' && { enableNumbering: fields.has('enableNumbering') }) };
    void run(async () => {
      const current = step === 'review' ? await api<SetupPage>('/complete', 'POST', body)
        : await api<SetupPage>('/' + step, 'PUT', body);
      setView(current);
      setEdit(undefined);
    }, step === 'review' ? 'Gesellschaft und Niederlassung angelegt.' : 'Entwurf gespeichert.',
    'Bitte alle Pflichtfelder ausfüllen und das Kürzel prüfen.');
  }

  if (step === 'existing' || step === 'completed') return <div ref={panel} tabIndex={-1}>
    <Panel icon={CircleCheck} titleId="wizard-result" title={step === 'completed' ? 'Einrichtung abgeschlossen' : 'Gesellschaft vorhanden'}>
      <p>{step === 'completed'
        ? 'Ihre erste Gesellschaft und Niederlassung sind eingerichtet. Prüfen Sie anschließend die weiteren Schritte der Ersteinrichtung.'
        : 'Dieser Mandant hat bereits eine Gesellschaft. Sie können weitere Gesellschaften in der Unternehmensstruktur anlegen.'}</p>
      <div><button type="button" className="craft-action primary" disabled={busy} onClick={() => open(view.companyId)}>
        {view.companyId ? 'Gesellschaft öffnen' : 'Unternehmensstruktur öffnen'}
      </button></div>
    </Panel>
  </div>;

  return <div className="setup-flow" ref={panel} tabIndex={-1}>
    <ol aria-label="Einrichtungsschritte" className="setup-steps">
      {stages.map(([id, label], index) => <li key={id} aria-current={step === id ? 'step' : undefined}>
        <span aria-hidden="true">{index + 1}</span> {label}
      </li>)}
    </ol>
    <Panel icon={ListChecks} titleId="wizard-step" title={step === 'company' ? 'Erste Gesellschaft' : step === 'branch' ? 'Erste Niederlassung' : 'Angaben prüfen'}>
      {step !== 'company' && <dl className="org-profile">
        <div><dt>Firmenname</dt><dd>{view.name}</dd></div>
        <div><dt>Rechtsform</dt><dd>{view.legalForm}</dd></div>
        <div><dt>Sitz</dt><dd>{view.seat}</dd></div>
      </dl>}
      <form className="setup-inputs" key={step} onSubmit={submit} autoComplete="off">
        {step === 'company' && <div className="org-fields">
          <label>Firmenname<input name="name" disabled={busy} required maxLength={120} defaultValue={view.name ?? ''} /></label>
          <label>Rechtsform<input name="legalForm" disabled={busy} required maxLength={120} defaultValue={view.legalForm ?? ''} /></label>
          <label>Sitz<input name="seat" disabled={busy} required maxLength={120} defaultValue={view.seat ?? ''} /></label>
        </div>}
        {step === 'branch' && <>
          <div className="org-fields">
            <label>Name der Niederlassung<input name="name" disabled={busy} required maxLength={120} defaultValue={view.branchName ?? ''} /></label>
            <label>Kürzel<input name="code" disabled={busy} required pattern="[a-zA-Z0-9_\-]{1,24}" maxLength={24}
              defaultValue={view.branchCode ?? ''} aria-describedby="code-hint" />
              <small id="code-hint">Bis zu 24 Zeichen aus A–Z, a–z, 0–9, Bindestrich und Unterstrich.</small></label>
          </div>
          {view.canEnableNumbering && <div className="context-help-field-heading">
            <label className="permission-check">
              <input name="enableNumbering" type="checkbox" disabled={busy} defaultChecked={view.enableNumbering} />
              Interne Rechenbelege (M36) und deren Nummernkreise aktivieren
            </label>
            <ContextHelp topic="Interne Rechenbelege (M36)" text="Die Aktivierung ist freiwillig. M36 ermöglicht interne Rechenbelege und ist auch für Angebote und eigene Auftragsnummernformate erforderlich. Die Auswahl aktiviert keine Rechnungsstellung und legt keine Nummernkreise an. Briefkopf und Nummernkreise richten Sie später in der Unternehmenskonfiguration ein." />
          </div>}
        </>}
        {step === 'review' && <dl className="org-profile">
          <div><dt>Niederlassung</dt><dd>{view.branchName}</dd></div>
          <div><dt>Kürzel</dt><dd>{view.branchCode}</dd></div>
          <div><dt>Interne Rechenbelege (M36)</dt><dd>{view.enableNumbering ? 'Aktivieren' : 'Deaktiviert lassen'}</dd></div>
        </dl>}
        {step !== 'company' && <button className="craft-link" type="button" disabled={busy}
          onClick={() => setEdit('company')}>Gesellschaft ändern</button>}
        {step === 'review' && <button className="craft-link" type="button" disabled={busy}
          onClick={() => setEdit('branch')}>Niederlassung ändern</button>}
        <button type="submit" className="craft-action primary" disabled={busy}>
          {step === 'company' ? 'Gesellschaft vormerken' : step === 'branch' ? 'Angaben prüfen' : 'Einrichtung abschließen'}
        </button>
      </form>
      <button type="button" className="craft-action" disabled={busy} onClick={leave}>Später fortsetzen</button>
      <p className="setup-note">Sie können den Entwurf nach jedem Schritt mit demselben Konto fortsetzen.
        Erst der Abschluss legt die Gesellschaft an.</p>
    </Panel>
  </div>;
}
