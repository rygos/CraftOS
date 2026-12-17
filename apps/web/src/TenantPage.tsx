import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Panel } from './design';
import { OrganizationPanel, type Organization, type OrganizationRequest } from './OrganizationPanel';
import { UserPanel, type Profile } from './UserPanel';
import { type Mode, type Session } from './SignInPanel';
import { FactorPanel } from './FactorPanel';
import { ExternalPanel } from './ExternalPanel';
import { PasskeyError, provePasskey } from './passkeys';
import { ApiTokens, DevicePanel } from './AccessPanels';
import { NetworkRules, Permissions } from './PermissionPanels';
import { AuditPanel } from './AuditPanel';
import { CompanySettingsPanel, type CompanySetup } from './CompanySettingsPanel';
import { SetupWizard, type SetupPage } from './SetupWizard';
import { PrivacyPanel } from './PrivacyPanel';
import { CustomersPanel } from './CustomersPanel';
import { CatalogPanel } from './CatalogPanel';
import { DocumentPanel } from './DocumentPanel';
import { TemplatePanel } from './TemplatePanel';
import { SearchPanel } from './SearchPanel';
import { TransferPanel } from './TransferPanel';
import type { CostWorkspace } from './calculations';
import type { CompanyMatches } from './templates';
import type { DocumentPage } from './documents';
import type { Products } from './catalog';
import { PortalPanel } from './FeedbackPanel';
import type { CustomerPage } from './customers';

type Account = { userId: string; tenantIds: string[] };
type Tenant = {
  id: string; name: string; revision: number; canManage: boolean; members: string[];
  canRename: boolean; canEditGroups: boolean;
};
const messages: Record<number, string> = {
  400: 'Eingaben prüfen: Name oder Konto-ID ist ungültig.',
  401: 'Zugang ungültig oder abgelaufen. Bitte erneut anmelden.',
  429: 'Zu viele Anmeldungen. Warten Sie eine Minute und versuchen Sie es erneut.',
  403: 'Diese Änderung ist für Ihr Konto nicht erlaubt.',
  404: 'Mandant nicht verfügbar. Bitte die Liste aktualisieren.',
  409: 'Stand oder Mitgliedschaft hat sich geändert. Bitte aktualisieren.'
};

export function TenantPage() {
  const access = useRef('');
  const [session, setSession] = useState<Session>();
  const [accessRevision, setAccessRevision] = useState(0);
  const [account, setAccount] = useState<Account>();
  const [profile, setProfile] = useState<Profile>();
  const [showUsers, setShowUsers] = useState(false);
  useEffect(() => {
    const root = document.documentElement;
    if (profile) {
      root.dataset.appearance = profile.theme;
      root.dataset.density = profile.density;
    }
    return () => {
      delete root.dataset.appearance;
      delete root.dataset.density;
    };
  }, [profile]);
  const [tenant, setTenant] = useState<Tenant>();
  const [organization, setOrganization] = useState<Organization>();
  const [setup, setSetup] = useState<CompanySetup>();
  const [wizard, setWizard] = useState<SetupPage>();
  const [wizardLoad, setWizardLoad] = useState(0);
  const [privacy, setPrivacy] = useState(false);
  const [customers, setCustomers] = useState<CustomerPage>();
  const [catalog, setCatalog] = useState<Products>();
  const [documents, setDocuments] = useState<DocumentPage>();
  const [templateCompanies, setTemplateCompanies] = useState<CompanyMatches>();
  const [searching, setSearching] = useState(false);
  const [transferring, setTransferring] = useState(false);
  const [costs, setCosts] = useState<{ Panel: typeof import('./CalculationPanel').CalculationPanel; initial: CostWorkspace }>();
  const [quotes, setQuotes] = useState<{ Panel: typeof import('./QuotePanel').QuotePanel; first: CompanyMatches }>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [nextName, setNextName] = useState('');
  const [member, setMember] = useState('');
  const request = useRef('');

  function clearSelection() {
    setPrivacy(false);
    setCustomers(undefined);
    setCatalog(undefined);
    setDocuments(undefined);
    setTemplateCompanies(undefined);
    setSearching(false);
    setTransferring(false);
    setCosts(undefined);
    setQuotes(undefined);
    setWizard(undefined);
    setOrganization(undefined);
    setSetup(undefined);
    setTenant(undefined);
    setMember('');
    setNextName('');
  }

  function setLogin(current: Session) {
    access.current = current.access;
    setSession(current);
  }

  async function logout() {
    if (busy) return;
    if (!session) { disconnect(); return; }
    setBusy(true);
    let ended = false;
    try {
      await send('/sessions/' + session.sessionId, 'DELETE');
      ended = true;
    } catch (reason) { ended = reason === 401 || reason === 404; }
    finally {
      disconnect();
      if (!ended) setError('Lokal abgemeldet. Der Server konnte die Abmeldung nicht bestätigen. Prüfen Sie Ihre Geräte.');
      setBusy(false);
    }
  }

  function disconnect() {
    setSession(undefined);
    clearSelection();
    access.current = '';
    request.current = '';
    setAccount(undefined);
    setProfile(undefined);
    setShowUsers(false);
    setNotice('');
    setError('');
  }

  function api<T>(path = '', method = 'GET', body?: object): Promise<T> {
    return send<T>('/tenants' + path, method, body);
  }

  function users<T>(path: string, method = 'GET', body?: object): Promise<T> {
    return send<T>('/users' + path, method, body);
  }

  async function send<T>(path: string, method = 'GET', body?: object): Promise<T> {
    const response = await requestData(path, method, body);
    return response.status === 204 ? undefined as T : response.json();
  }

  async function requestData(path: string, method: string, body?: object) {
    const response = await fetch(`/api/v1${path}`, {
      method, redirect: 'error', credentials: path.startsWith('/auth/sso/') ? 'same-origin' : 'omit', cache: 'no-store',
      signal: AbortSignal.timeout(path.includes('/documents') ? 65000 : 12000),
      headers: { ...(access.current ? { Authorization: `Bearer ${access.current}` } : {}), 'Content-Type': 'application/json' },
      body: body && JSON.stringify(body)
    });
    if (!response.ok) throw response.status;
    return response;
  }

  async function perform(action: () => Promise<void>, success: string, invalid?: string) {
    if (busy) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await action();
      setNotice(success);
    } catch (reason) {
      if (!account || reason === 401) disconnect();
      else if (privacy && (reason === 403 || reason === 409)) {
        setError(reason === 403
          ? 'Identität oder Bestätigung ungültig. Prüfen Sie Ihr lokales Passwort und bei aktiver App einen neuen Code.'
          : 'Daten oder Umfang haben sich geändert. Fordern Sie eine neue Auskunft an.');
        return;
      } else if (quotes && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben prüfen.') : reason === 409
          ? 'Stand, Währung oder Übersetzung prüfen. Bei parallelen Änderungen den Versionsverlauf aktualisieren.'
          : reason === 413 ? 'Dieser Entwurf ist zu umfangreich.'
          : 'Angebot konnte nicht verarbeitet werden. Versuchen Sie es erneut.');
        return;
      } else if (costs && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Eingaben prüfen.') : reason === 409
          ? 'Vorgaben oder Leistungsstand geändert. Öffnen Sie die Kalkulation erneut.'
          : reason === 413 ? 'Bitte den Umfang der Kalkulation reduzieren.'
          : 'Berechnung oder Abruf unterbrochen. Versuchen Sie es erneut.');
        return;
      } else if (transferring && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Dateiformat oder Angaben prüfen.') : reason === 409
          ? 'Vorschau abgelaufen oder Bestand geändert. Prüfen Sie die Datei erneut.'
          : reason === 413 ? 'Bitte eine Datei bis 1 MiB auswählen.'
          : 'Übertragung unterbrochen. Prüfen Sie den Bestand vor einem erneuten Import.');
        return;
      } else if (searching && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben prüfen.') : reason === 409
          ? 'Der Stand hat sich geändert. Laden Sie die Daten neu.'
          : 'Die Anfrage ist fehlgeschlagen. Prüfen Sie die Verbindung und versuchen Sie es erneut.');
        return;
      } else if (templateCompanies && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben prüfen.') : reason === 409
          ? 'Die Vorlage oder ihre Daten haben sich geändert. Laden Sie die aktuelle Fassung neu.'
          : 'Die Ausgabe ist nicht verfügbar. Versuchen Sie es später erneut.');
        return;
      } else if (documents && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte prüfen Sie die Angaben und das Belegdatum.') : reason === 409
          ? 'Der Stand hat sich geändert oder die Nummer ist bereits vergeben. Laden Sie die Mappe erneut.'
          : reason === 413 ? 'Diese Datei ist größer als 4 MiB.'
          : reason === 503 ? 'Der Speicher oder Prüfdienst ist nicht verfügbar. Versuchen Sie es später erneut.'
          : 'Übertragung unterbrochen. Prüfen Sie vor einer Wiederholung die Mappe und die gesperrten Uploads.');
        return;
      } else if (catalog && reason !== 403) {
        setError(reason === 400 ? (invalid ?? 'Bitte prüfen Sie die Eingabe.') : reason === 404
          ? 'Kein Treffer im aktuellen Zugriff. Prüfen Sie Nummer, Codeart oder Freigabe.'
          : reason === 409 ? 'Die Nummer ist belegt, die Zuordnung ist unzulässig oder der Stand hat sich geändert. Prüfen Sie die Freigabe und aktualisieren Sie die Daten.'
          : reason === 413 ? 'Die Datei ist zu groß. Wählen Sie eine Datei bis 512 KiB.'
          : 'Anfrage fehlgeschlagen. Prüfen Sie die Verbindung und den gespeicherten Stand.');
        return;
      } else if (customers && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben prüfen.') : reason === 409
          ? 'Die Kundennummer oder Bezeichnung ist belegt, ein Zeitraum überschneidet sich oder der Stand hat sich geändert. Prüfen Sie die Eingabe und aktualisieren Sie das Profil.'
          : 'Anfrage fehlgeschlagen. Prüfen Sie die Verbindung und den gespeicherten Stand.');
        return;
      } else if (wizard && (reason === 400 || reason === 409 || reason === 503)) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben prüfen.') : reason === 409
          ? 'Der Entwurf hat sich geändert. Bitte aktualisieren Sie die Einrichtung.'
          : 'Der Stand ist unklar. Bitte aktualisieren Sie die Einrichtung und prüfen Sie den letzten Schritt.');
        return;
      } else if (setup && (reason === 400 || reason === 409)) {
        setError(reason === 400 ? (invalid ?? 'Bitte prüfen Sie Ihre Angaben.')
          : 'Stand oder Nummernkreis hat sich geändert. Aktualisieren Sie die Konfiguration. Bereits vergebene Nummern sind gesperrt.');
        return;
      } else if (organization && (reason === 400 || reason === 409)) {
        setError(reason === 400 ? 'Bitte prüfen Sie die Eingaben und das gewählte Konto.'
          : 'Der Stand hat sich geändert oder das Kürzel ist belegt. Eingabe prüfen oder aktualisieren.');
        return;
      } else if (reason !== 400) clearSelection();
      if (!account && reason === 401) {
        setError('Anmeldung ungültig. Prüfen Sie Ihre Angaben und verwenden Sie bei aktiver App einen neuen Code.');
        return;
      }
      if (reason instanceof PasskeyError) { setError(reason.message); return; }
      setError(reason === 400 && invalid ? invalid : (typeof reason === 'number' && messages[reason]) || 'Anfrage fehlgeschlagen. Verbindung prüfen und aktualisieren.');
    } finally { setBusy(false); }
  }

  function show(view: Tenant) {
    setTenant(view);
    setNextName(view.name);
    setMember('');
  }

  function refresh(id?: string) {
    clearSelection();
    void perform(async () => {
      const current = await api<Account>();
      setProfile(await users<Profile>('/me'));
      setAccount(current);
      if (id && current.tenantIds.includes(id)) show(await api<Tenant>(`/${id}`));
    }, 'Zugehörigkeiten aktualisiert.');
  }

  async function enter(current: Session) {
    setLogin(current);
    setProfile(await users<Profile>('/me'));
    setAccount(await api<Account>());
  }

  function signIn(mode: Mode, values: FormData) {
    void perform(async () => {
      const data = Object.fromEntries(values);
      if (mode === 'recover') {
        await send('/auth/recover', 'POST', data);
        return;
      }
      await enter(mode === 'passkey'
        ? await send<Session>('/auth/passkeys/finish', 'POST', { ...data, ...await provePasskey(send) })
        : await send<Session>('/auth/' + mode, 'POST', data));
    }, mode === 'recover' ? 'Faktoren zurückgesetzt. Bitte erneut anmelden.' : 'Angemeldet.',
      'Prüfen Sie Gerätename und Eingaben. Verwenden Sie für ein neues Passwort 15 bis 256 Zeichen.');
  }

  function connect(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    access.current = String(new FormData(event.currentTarget).get('access')).trim();
    event.currentTarget.reset();
    refresh();
  }

  function create(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const name = new FormData(form).get('name');
    request.current ||= crypto.randomUUID();
    void perform(async () => {
      const view = await api<Tenant>('', 'POST', { name, requestId: request.current });
      request.current = '';
      form.reset();
      setAccount(current => {
        if (!current || current.tenantIds.includes(view.id)) return current;
        return { ...current, tenantIds: [...current.tenantIds, view.id] };
      });
      show(view);
    }, 'Mandant angelegt.');
  }

  function membership(userId: string, method: 'PUT' | 'DELETE') {
    if (!tenant) return;
    const path = `/${tenant.id}/members/${encodeURIComponent(userId.trim())}?revision=${tenant.revision}`;
    void perform(async () => show(await api<Tenant>(path, method)),
      method === 'PUT' ? 'Mitglied hinzugefügt.' : 'Mitglied entfernt.');
  }

  function structure({ path, method, data, notice }: OrganizationRequest) {
    if (!tenant) return;
    const url = `/${tenant.id}/organization${path}`;
    const body = method === 'GET' ? undefined : { ...data, revision: organization?.revision };
    void perform(async () => setOrganization(await api<Organization>(url, method, body)), notice);
  }

  if (account && showUsers && profile) return <UserPanel profile={profile} setProfile={setProfile}
    api={users} disconnect={logout} expired={disconnect} close={() => {
      setShowUsers(false);
      refresh(tenant?.id);
    }} />;

  if (account && tenant && (customers || catalog || documents || templateCompanies || searching || transferring || costs || quotes)) return <>
    <a className="craft-skip" href="#inhalt">Zum Inhalt</a>
    <header className="craft-bar"><div className="craft-wrap"><span>CraftOS</span><span>{tenant.name}</span>
      <button className="craft-link" disabled={busy} onClick={logout}>Abmelden</button></div></header>
    <main className="craft-wrap craft-main tenancy organization" id="inhalt" tabIndex={-1}>
      <div className="tenant-row">
        <button className="craft-link" disabled={busy} onClick={() => refresh(tenant.id)}>Zur Mandantenverwaltung</button>
      </div>
      <header className="craft-intro"><h1>{quotes ? 'Angebote' : costs ? 'Kalkulation' : transferring ? 'Datenaustausch' : searching ? 'Globale Suche' : templateCompanies ? 'Dokumentvorlagen' : documents ? 'Dokumentablage' : catalog ? 'Artikelstamm' : 'Kundenstamm'}</h1><p>{tenant.name}</p></header>
      <div role={error ? 'alert' : 'status'}>{busy ? 'Bitte warten …' : error || notice}</div>
      {quotes && <quotes.Panel key={tenant.id} first={quotes.first} run={perform} busy={busy}
        file={async path => (await requestData('/tenants/' + tenant.id + path, 'GET')).blob()}
        clear={() => { setError(''); setNotice(''); }}
        api={(path, method, data) => api('/' + tenant.id + path, method, data)} />}
      {costs && <costs.Panel key={tenant.id} initial={costs.initial} run={perform} busy={busy}
        file={async path => (await requestData('/tenants/' + tenant.id + path, 'GET')).blob()}
        clear={() => { setError(''); setNotice(''); }}
        api={(path, method, data) => api('/' + tenant.id + path, method, data)} />}
      {transferring && <TransferPanel key={tenant.id} run={perform} busy={busy}
        clear={() => { setError(''); setNotice(''); }}
        download={body => requestData('/tenants/' + tenant.id + '/transfers/export', 'POST', body)}
        api={(path, method, data) => api('/' + tenant.id + '/transfers' + path, method, data)} />}
      {searching && <SearchPanel key={tenant.id} run={perform} busy={busy}
        members={tenant.members.filter(id => id !== account.userId)}
        file={async path => (await requestData('/tenants/' + tenant.id + path, 'GET')).blob()}
        clear={() => { setError(''); setNotice(''); }}
        api={(path, method, data) => api('/' + tenant.id + path, method, data)} />}
      {templateCompanies && <TemplatePanel key={tenant.id} first={templateCompanies} run={perform} busy={busy}
        pdf={async (path, data) => (await requestData('/tenants/' + tenant.id + path, 'POST', data)).blob()}
        clear={() => { setError(''); setNotice(''); }}
        api={(path, method, data) => api('/' + tenant.id + path, method, data)} />}
      {documents && <DocumentPanel key={tenant.id} first={documents} run={perform} busy={busy}
        members={tenant.members.filter(id => id !== account.userId)}
        file={async path => (await requestData('/tenants/' + tenant.id + path, 'GET')).blob()}
        clear={() => { setError(''); setNotice(''); }}
        api={(path, method, data) => api('/' + tenant.id + path, method, data)} />}
      {catalog && <CatalogPanel key={tenant.id} first={catalog} run={perform} busy={busy}
        file={async path => (await requestData('/tenants/' + tenant.id + path, 'GET')).blob()}
        clear={() => { setError(''); setNotice(''); }}
        api={(path, method, data) => api('/' + tenant.id + path, method, data)} />}
      {customers && <CustomersPanel key={tenant.id} first={customers} run={perform} busy={busy}
        preview={(path, method, data) => api('/' + tenant.id + path, method, data)}
        clear={() => { setError(''); setNotice(''); }}
        api={(path, method, data) => api('/' + tenant.id + '/crm' + path, method, data)} />}
    </main>
  </>;

  if (account && session && tenant && privacy) return <>
    <a className="craft-skip" href="#inhalt">Zum Inhalt</a>
    <header className="craft-bar"><div className="craft-wrap"><span>CraftOS</span><span>{tenant.name}</span>
      <button className="craft-link" disabled={busy} onClick={logout}>Abmelden</button></div></header>
    <main className="craft-wrap craft-main tenancy organization" id="inhalt" tabIndex={-1}>
      <div className="tenant-row">
        <button className="craft-link" disabled={busy} onClick={() => refresh(tenant.id)}>Zur Mandantenverwaltung</button>
      </div>
      <header className="craft-intro"><h1>Meine Daten</h1><p>{tenant.name}</p></header>
      <div role={error ? 'alert' : 'status'}>{busy ? 'Bitte warten …' : error || notice}</div>
      <PrivacyPanel key={tenant.id} run={perform} busy={busy}
        api={(path, method, data) => api('/' + tenant.id + '/privacy' + path, method, data)} />
    </main>
  </>;

  function openWizard() {
    if (!tenant?.canManage) return;
    void perform(async () => {
      setWizard(await api<SetupPage>('/' + tenant.id + '/setup'));
      setWizardLoad(value => value + 1);
    }, 'Einrichtung geladen.');
  }

  if (account && tenant && wizard) return <>
    <a className="craft-skip" href="#inhalt">Zum Inhalt</a>
    <header className="craft-bar"><div className="craft-wrap"><span>CraftOS</span><span>{tenant.name}</span>
      <button className="craft-link" disabled={busy} onClick={logout}>Abmelden</button></div></header>
    <main className="craft-wrap craft-main tenancy organization" id="inhalt" tabIndex={-1}>
      <div className="tenant-row">
        <button className="craft-link" disabled={busy} onClick={() => refresh(tenant.id)}>Zur Mandantenverwaltung</button>
        <button className="craft-action" disabled={busy} onClick={openWizard}>Aktualisieren</button>
      </div>
      <header className="craft-intro"><h1>Einrichtungsassistent</h1><p>{tenant.name}</p></header>
      <div role={error ? 'alert' : 'status'}>{busy ? 'Bitte warten …' : error || notice}</div>
      <SetupWizard key={wizardLoad} view={wizard} setView={setWizard} run={perform} busy={busy}
        api={(path, method, data) => api('/' + tenant.id + '/setup' + path, method, data)}
        open={id => {
          setWizard(undefined);
          structure({ path: id ? '/companies/' + id : '', method: 'GET', notice: 'Unternehmensstruktur geladen.' });
        }} />
    </main>
  </>;

  function openSettings(companyId: string) {
    if (!tenant?.canManage || organization?.selected?.id !== companyId) return;
    void perform(async () => setSetup(await api<CompanySetup>('/' + tenant.id + '/organization/companies/' + companyId + '/configuration')),
      'Unternehmenskonfiguration geladen.');
  }

  if (account && tenant && organization?.selected && setup) {
    const company = organization.selected;
    const url = '/' + tenant.id + '/organization/companies/' + company.id;
    return <>
      <a className="craft-skip" href="#inhalt">Zum Inhalt</a>
      <header className="craft-bar"><div className="craft-wrap"><span>CraftOS</span><span>{tenant.name}</span>
        <button className="craft-link" disabled={busy} onClick={logout}>Abmelden</button></div></header>
      <main className="craft-wrap craft-main tenancy organization" id="inhalt" tabIndex={-1}>
        <div className="tenant-row">
          <button className="craft-link" disabled={busy} onClick={() => {
            setSetup(undefined);
            structure({ path: '/companies/' + company.id, method: 'GET', notice: 'Gesellschaft geladen.' });
          }}>Zur Gesellschaft</button>
          <button className="craft-action" disabled={busy} onClick={() => openSettings(company.id)}>Aktualisieren</button>
        </div>
        <header className="craft-intro"><h1>Unternehmenskonfiguration</h1>
          <p>{company.name} · Stand {setup.revision}</p></header>
        <div role={error ? 'alert' : 'status'}>{busy ? 'Bitte warten …' : error || notice}</div>
        <CompanySettingsPanel view={setup} setView={setSetup} run={perform} busy={busy}
          api={(path, method, data) => api(url + '/configuration' + path, method, data)} />
      </main>
    </>;
  }

  if (account && tenant && organization) return <>
    <a className="craft-skip" href="#inhalt">Zum Inhalt</a>
    <header className="craft-bar"><div className="craft-wrap"><span>CraftOS</span><span>{tenant.name}</span>
      <button className="craft-link" disabled={busy} onClick={logout}>Abmelden</button></div></header>
    <main className="craft-wrap craft-main tenancy organization" id="inhalt" tabIndex={-1}>
      <div className="tenant-row">
        <button className="craft-link" disabled={busy} onClick={() => refresh(tenant.id)}>Zur Mandantenverwaltung</button>
        <button className="craft-action" disabled={busy} onClick={() => structure({
          path: '', method: 'GET', notice: 'Unternehmensstruktur aktualisiert.'
        })}>Aktualisieren</button>
      </div>
      <header className="craft-intro"><h1>Unternehmensstruktur</h1>
        <p>{tenant.name} · Stand {organization.revision} · {tenant.canManage ? 'Verwaltung' :
          tenant.canEditGroups ? 'Gruppen bearbeiten' : 'Lesezugriff'}</p>
      </header>
      <div role={error ? 'alert' : 'status'}>{busy ? 'Bitte warten …' : error || notice}</div>
      <OrganizationPanel key={`${organization.revision}:${organization.selected?.id ?? ''}`}
        view={organization} canManage={tenant.canManage} canEditGroups={tenant.canEditGroups} openSettings={openSettings}
        api={(path, method, data) => api('/' + tenant.id + '/organization' + path, method, data)} run={perform}
        busy={busy} request={structure} clearMessage={() => { setError(''); setNotice(''); }} />
    </main>
  </>;

  return <>
    <a className="craft-skip" href="#inhalt">Zum Inhalt</a>
    <header className="craft-bar"><div className="craft-wrap"><span>CraftOS</span><a className="craft-link" href="/">Systemstatus</a></div></header>
    <main className="craft-wrap craft-main tenancy" id="inhalt" tabIndex={-1}>
      <header className="craft-intro"><h1>Mandantenverwaltung</h1><p>Lokale Entwicklung · Nur synthetische Daten verwenden.</p></header>
      {!account ? <>
        <ExternalPanel api={send} run={perform} busy={busy} enter={enter} signIn={signIn} />
        <Panel titleId="connect" title="Testkonto verbinden">
          <p>Verwenden Sie den einstündigen Zugang aus der lokalen Testumgebung. Er wird nicht im Browser gespeichert.</p>
          <form onSubmit={connect} autoComplete="off">
            <label>Lokaler Zugang<input type="password" name="access" autoComplete="off" required maxLength={64} /></label>
            <button className="craft-action primary" disabled={busy}>Verbinden</button>
          </form>
        </Panel>
      </> : <>
        <Panel titleId="account" title="Mein Zugang">
          <div className="tenant-row"><strong>{profile?.account.displayName}</strong>
            <button type="button" className="craft-action" disabled={busy} onClick={() => setShowUsers(true)}>Mein Profil</button></div>
          <div className="tenant-row"><div><p>Meine Konto-ID</p><code data-testid="account-id">{account.userId}</code></div>
            <button className="craft-action" disabled={busy} onClick={logout}>Abmelden</button></div>
          <div className="tenant-row">
            <label>Aktiver Mandant<select disabled={busy} value={tenant?.id ?? ''} onChange={event => {
              const id = event.target.value;
              clearSelection();
              setNotice('');
              if (id) void perform(async () => show(await api<Tenant>(`/${id}`)), 'Mandant gewechselt.');
            }}>
              <option value="">{account.tenantIds.length ? 'Bitte auswählen' : 'Noch keine Zugehörigkeit'}</option>
              {account.tenantIds.map(id => <option key={id}>{id}</option>)}
            </select></label>
            <button className="craft-action" disabled={busy} onClick={() => refresh(tenant?.id)}>Aktualisieren</button>
          </div>
        </Panel>
        {session && <PortalPanel key={session.sessionId} api={send} run={perform} busy={busy} />}
        {profile?.canManageUsers && <NetworkRules api={send} run={perform} busy={busy} />}
        {profile?.canManageUsers && <AuditPanel api={send} run={perform} busy={busy} />}
        {session && <FactorPanel api={send} run={perform} busy={busy} retired={() => setAccessRevision(n => n + 1)} />}
        {session && <DevicePanel key={accessRevision} api={send} run={perform} busy={busy} current={session} onRenew={setLogin} />}
        <Panel titleId="create" title="Neuer Mandant">
          <form onSubmit={create}>
            <label>Neuer Mandantenname<input name="name" required maxLength={120} disabled={busy} onChange={() => { request.current = ''; }} /></label>
            <button className="craft-action primary" disabled={busy}>Mandant anlegen</button>
          </form>
        </Panel>
      </>}
      <div role={error ? 'alert' : 'status'}>{busy ? 'Bitte warten …' : error || notice}</div>
      {tenant && <Panel titleId="tenant" title={tenant.name}>
        <p>Mandanten-ID: <code data-testid="tenant-id">{tenant.id}</code> · Stand {tenant.revision}</p>
        <ApiTokens key={tenant.id + ':' + accessRevision} api={send} run={perform} busy={busy} tenantId={tenant.id} />
        <div className="org-actions">
          <button className="craft-action" disabled={busy} onClick={() => void perform(async () => {
            setCustomers(await api<CustomerPage>('/' + tenant.id + '/crm/customers/search', 'POST', {}));
          }, 'Kundenliste geladen.')}>Kundenstamm</button>
          <button className="craft-action" disabled={busy} onClick={() => void perform(async () => {
            setCatalog(await api<Products>('/' + tenant.id + '/catalog/products/search', 'POST', {}));
          }, 'Artikelliste geladen.')}>Artikelstamm</button>
          <button className="craft-action" disabled={busy} onClick={() => void perform(async () => {
            setDocuments(await api<DocumentPage>('/' + tenant.id + '/documents'));
          }, 'Dokumente geladen.')}>Dokumentablage</button>
          <button className="craft-action" disabled={busy} onClick={() => void perform(async () => {
            setTemplateCompanies(await api<CompanyMatches>('/' + tenant.id + '/organization/search', 'POST', { query: '' }));
          }, 'Gesellschaften geladen.')}>Dokumentvorlagen</button>
          <button className="craft-action" disabled={busy} onClick={() => {
            setError(''); setNotice(''); setSearching(true);
          }}>Globale Suche</button>
          <button className="craft-action" disabled={busy} onClick={() => void perform(async () => {
            const [{ CalculationPanel }, initial] = await Promise.all([
              import('./CalculationPanel'), api<CostWorkspace>('/' + tenant.id + '/sales/cost-policy'),
            ]);
            setCosts({ Panel: CalculationPanel, initial });
          }, 'Kalkulation geladen.')}>Kalkulation</button>
          <button className="craft-action" disabled={busy} onClick={() => void perform(async () => {
            const [{ QuotePanel }, first] = await Promise.all([
              import('./QuotePanel'), api<CompanyMatches>('/' + tenant.id + '/organization/search', 'POST', { query: '' }),
            ]);
            setQuotes({ Panel: QuotePanel, first });
          }, 'Gesellschaften geladen.')}>Angebote</button>
          {tenant.canManage && <button className="craft-action" disabled={busy} onClick={() => {
            setError(''); setNotice(''); setTransferring(true);
          }}>Datenaustausch</button>}
          {tenant.canManage && <button className="craft-action primary" disabled={busy} onClick={openWizard}>Einrichtungsassistent</button>}
          {session && <button className="craft-action" disabled={busy} onClick={() => {
            setNotice('');
            setError('');
            setPrivacy(true);
          }}>Meine Daten</button>}
          <button className="craft-action" disabled={busy} onClick={() => structure({
          path: '', method: 'GET', notice: 'Unternehmensstruktur geladen.'
        })}>Unternehmensstruktur</button></div>
        {!tenant.canRename && !tenant.canEditGroups && <p>Sie haben Lesezugriff.</p>}
        {tenant.canEditGroups && !tenant.canManage && <p>Sie können Unternehmensgruppen bearbeiten.</p>}
        {tenant.canRename && <form onSubmit={event => {
            event.preventDefault();
            void perform(async () => show(await api<Tenant>(`/${tenant.id}`, 'PUT', {
              name: nextName, revision: tenant.revision
            })), 'Name gespeichert.');
          }}>
            <label>Anzeigename<input required maxLength={120} disabled={busy} value={nextName} onChange={e => setNextName(e.target.value)} /></label>
            <button className="craft-action" disabled={busy}>Name speichern</button>
          </form>}
        {tenant.canManage && <>
          <Permissions key={tenant.id + ':' + tenant.revision} api={send} run={perform} busy={busy} tenantId={tenant.id} />
          <h3>Mitglieder</h3>
          <ul>{tenant.members.map(id => <li key={id} className="tenant-row"><code>{id}</code>
            {id === account?.userId ? <span>Verwaltung (Sie)</span> : <button className="craft-action" disabled={busy}
              aria-label={`Entfernen: ${id}`} onClick={() => membership(id, 'DELETE')}>Entfernen</button>}
          </li>)}</ul>
          <form onSubmit={event => { event.preventDefault(); membership(member, 'PUT'); }}>
            <label>Konto-ID des neuen Mitglieds<input required maxLength={36} pattern="[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}" disabled={busy}
              value={member} onChange={e => setMember(e.target.value)} /></label>
            <button className="craft-action" disabled={busy}>Mitglied hinzufügen</button>
          </form>
        </>}
      </Panel>}
      {tenant?.canManage && <AuditPanel key={tenant.id} tenantId={tenant.id} api={send} run={perform} busy={busy} />}
    </main>
  </>;
}
