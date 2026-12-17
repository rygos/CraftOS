import { FileCheck2, FileText, ShieldCheck, Trash2 } from 'lucide-react';
import { useEffect, useState, type FormEvent } from 'react';
import { Panel } from './design';
import { TotpInput, type ProtectedApi } from './SignInPanel';

type PersonalCopy = {
  userId: string; scope: 'tenant' | 'tenant-and-profile';
  membership: {
    tenantId: string; tenantName: string; creator: boolean;
    companies: { id: string; name: string; legalFormAccess: string; seatAccess: string }[];
  };
  profile: { displayName: string; handle: string; theme: string; density: string } | null;
  tokens: { id: string; label: string; revokedAt: string | null; hold: { reason: string; reviewOn: string } | null }[];
};
type Disclosure = { caseId: string; copy: PersonalCopy; expiresAt: string; ticket: string };
type Erasure = { caseId: string; removed: number; blocked: number; profileReset: boolean };
type Props = {
  readonly busy: boolean; readonly api: ProtectedApi;
  readonly run: (fn: () => Promise<void>, success: string, invalid: string) => Promise<void>;
};

function Download({ copy }: { readonly copy: PersonalCopy }) {
  const [url, setUrl] = useState('');
  useEffect(() => {
    const blob = new Blob([JSON.stringify(copy, null, 2)], { type: 'application/json' });
    const objectUrl = URL.createObjectURL(blob);
    setUrl(objectUrl);
    return () => URL.revokeObjectURL(objectUrl);
  }, [copy]);
  return url && <a className="craft-link" download="craftos-datenauskunft.json" href={url}>Datenkopie herunterladen</a>;
}

export function PrivacyPanel({ busy, api, run }: Props) {
  const [report, setReport] = useState<Disclosure>();
  const [receipt, setReceipt] = useState<Erasure>();
  const [expired, setExpired] = useState(false);
  useEffect(() => {
    if (!report) return;
    const timeout = window.setTimeout(() => {
      setReport(undefined);
      setExpired(true);
    }, Math.max(0, Date.parse(report.expiresAt) - Date.now()));
    return () => window.clearTimeout(timeout);
  }, [report]);

  function request(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const fields = new FormData(event.currentTarget);
    const input = {
      scope: fields.has('profile') ? 'tenant-and-profile' : 'tenant',
      password: fields.get('password'), code: fields.get('code')
    };
    event.currentTarget.reset();
    void run(async () => {
      setReport(await api<Disclosure>('/disclose', 'POST', input));
      setExpired(false);
    }, 'Auskunft erstellt.', 'Prüfen Sie den Umfang und Ihre Anmeldedaten.');
  }

  function erase(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!report) return;
    const input = { ticket: report.ticket, scope: report.copy.scope, confirm: new FormData(event.currentTarget).has('confirm') };
    void run(async () => {
      try { setReceipt(await api<Erasure>('/erase', 'POST', input)); }
      finally { setReport(undefined); }
    }, 'Antrag bearbeitet.', 'Bitte bestätigen Sie den gewählten Umfang.');
  }

  if (receipt) return <Panel icon={FileCheck2} titleId="privacy-result" title="Löschung bearbeitet">
    <dl className="org-profile">
      <div><dt>Gelöschte API-Zugänge</dt><dd>{receipt.removed}</dd></div>
      <div><dt>Gesperrt aufbewahrt</dt><dd>{receipt.blocked}</dd></div>
      <div><dt>Kontoprofil</dt><dd>{receipt.profileReset ? 'Zurückgesetzt' : 'Unverändert'}</dd></div>
    </dl>
    <p>Kontokennung, Mitgliedschaft, Berechtigungen und geschützte Nachweise bleiben erhalten.</p>
    <p>Vorgangs-ID <code>{receipt.caseId}</code></p>
  </Panel>;

  if (!report) return <Panel icon={ShieldCheck} titleId="privacy-request" title="Auskunft und Löschung">
    {expired && <p role="alert">Die Auskunft ist abgelaufen. Bitte bestätigen Sie Ihre Identität erneut.</p>}
    <p>Sie erhalten Ihre Mitgliedschaft, Freigaben, Rechte und API-Zugänge für diesen Mandanten.
      Nur Sie können die Kopie in dieser Sitzung abrufen. Eine Löschung bestätigen Sie erst nach der Prüfung.</p>
    <form className="privacy-form" onSubmit={request} autoComplete="off">
      <div className="org-fields">
        <label>Aktuelles Passwort<input type="password" autoComplete="current-password" name="password" required maxLength={512} disabled={busy} /></label>
        <TotpInput required={false} />
      </div>
      <label className="permission-check"><input type="checkbox" name="profile" disabled={busy} />Kontoprofil einbeziehen</label>
      <button type="submit" className="craft-action primary" disabled={busy}>Auskunft anfordern</button>
    </form>
    <p>Das Kontoprofil gilt in allen Mandanten. Bei Anmeldung ohne lokales Passwort oder weiteren Auskunftswünschen
      wenden Sie sich an die Datenschutzstelle Ihres Betriebs.</p>
  </Panel>;

  const { copy } = report;
  const blocked = copy.tokens.filter(item => item.hold).length;
  return <div className="work-pair">
    <Panel icon={FileText} titleId="privacy-report" title="Ihre Datenauskunft">
      <dl className="org-profile">
        <div><dt>Mandant</dt><dd>{copy.membership.tenantName}</dd></div>
        <div><dt>Mitgliedschaft</dt><dd>{copy.membership.creator ? 'Erstellerkonto' : 'Mitglied'}</dd></div>
        <div><dt>Gesellschaften</dt><dd>{copy.membership.companies.length}</dd></div>
        {copy.profile && <div><dt>Kontoprofil</dt><dd>{copy.profile.displayName} · {copy.profile.handle}</dd></div>}
      </dl>
      {copy.tokens.length ? <ul>{copy.tokens.map(token => <li key={token.id}>
        <strong>{token.label}</strong> · {token.hold
          ? (token.hold.reason === 'legal-claim' ? 'Rechtsanspruch' : 'Aufbewahrungspflicht') + ' · Prüfung am ' + token.hold.reviewOn
          : 'Löschbar'}{token.revokedAt && ' · widerrufen'}
      </li>)}</ul> : <p>Keine API-Zugänge im gewählten Umfang.</p>}
      <p>Die Kopie enthält personenbezogene Daten. Speichern Sie sie nur an einem geschützten Ort.
        Die Anzeige endet nach fünf Minuten.</p>
      <div className="org-actions"><Download copy={copy} />
        <button className="craft-link" type="button" disabled={busy} onClick={() => setReport(undefined)}>Auskunft schließen</button>
      </div>
    </Panel>
    <Panel icon={Trash2} titleId="privacy-erase" title="Löschung prüfen">
      <p>Alle aufgeführten API-Zugänge verlieren ihre Gültigkeit. Betroffene Schnittstellen verlieren ihren Zugang.</p>
      <dl className="org-profile">
        <div><dt>Wird gelöscht</dt><dd>{copy.tokens.length - blocked}</dd></div>
        <div><dt>Gesperrt aufbewahrt</dt><dd>{blocked}</dd></div>
      </dl>
      {copy.profile && <p>Ihr Anzeigename und Ihre persönlichen Anzeigeoptionen werden für alle Mandanten zurückgesetzt.</p>}
      <p>Die Anmeldung, Mitgliedschaft und Freigaben bleiben für die weitere Nutzung bestehen.
        Audit-Einträge und Bearbeitungsnachweise bleiben geschützt.</p>
      <form className="privacy-form" onSubmit={erase}>
        <label className="permission-check"><input type="checkbox" name="confirm" required disabled={busy} />
          Ich bestätige die angezeigte Löschung. Sie kann nicht rückgängig gemacht werden.</label>
        <button type="submit" className="craft-action" disabled={busy}>Löschung bestätigen</button>
      </form>
    </Panel>
  </div>;
}
