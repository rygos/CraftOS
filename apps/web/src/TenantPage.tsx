import { Fragment, lazy, Suspense, useLayoutEffect, useRef, useState, type FormEvent } from 'react';
import { RefreshCw } from 'lucide-react';
import { Feedback } from './design';
import { AccessPage } from './AccessPage';
import { useAppearance } from './Appearance';
import { Dashboard } from './Dashboard';
import { Shell } from './Shell';
import { TenantAdministration } from './TenantAdministration';
import { titles, type Access, type Account, type Choices, type Destination, type Jump, type Tenant } from './workspace';
import type { SupplierIndex } from './suppliers';
import type { WarehouseIndex, WarehouseStart, WarehouseView } from './warehouses';
import type { TimePage } from './ownTimes';
import type { StaffAccess, StaffPage } from './staff';
import type { CalendarAccess, CalendarPage } from './calendar';
import { BoardSessions, type BoardSession } from './boardSession';
import type { BoardAccess, BoardPage } from './board';
import type { ResourceAccess, ResourcePage } from './resources';
import type { StockAccess, StockErrors, StockPage } from './stock';
import type { PurchaseAccess, Board } from './purchases';
import { companyPath, type BillingIndex, type InvoicePage } from './billing';
import type { ProjectIndex } from './projects';
import { DraftAttempts, unconfirmedDraft } from './draftAttempts';
import type { InvoiceSession } from './quoteInvoiceSource';
import type { QuoteSelection } from './QuotePanel';
import type { Quote, QuoteList } from './quotes';
import { OrganizationPanel, type Organization, type OrganizationRequest } from './OrganizationPanel';
import { UserPanel, type Profile } from './UserPanel';
import { type Mode, type Session } from './SignInPanel';
import { FactorPanel } from './FactorPanel';
import { ExternalPanel } from './ExternalPanel';
import { PasskeyError, provePasskey } from './passkeys';
import { DevicePanel } from './AccessPanels';
import { NetworkRules } from './PermissionPanels';
import { AuditPanel } from './AuditPanel';
import { CompanySettingsPanel, type CompanySetup } from './CompanySettingsPanel';
import { NumberSeriesOverview } from './NumberSeriesOverview';
import { SetupWizard, type SetupPage } from './SetupWizard';
import { SetupChecklist, TenantOnboardingInvitation } from './TenantOnboarding';
import { PrivacyPanel } from './PrivacyPanel';
import type { CostWorkspace } from './calculations';
import type { CompanyMatches } from './templates';
import type { DocumentPage } from './documents';
import { identify as findArticle, type Products, type ProductView } from './catalog';
import { PortalPanel } from './FeedbackPanel';
import type { CustomerDetail, CustomerKind, CustomerPage } from './customers';

const CustomersPanel = lazy(() => import('./CustomersPanel').then(module => ({ default: module.CustomersPanel })));
const CatalogPanel = lazy(() => import('./CatalogPanel').then(module => ({ default: module.CatalogPanel })));
const DocumentPanel = lazy(() => import('./DocumentPanel').then(module => ({ default: module.DocumentPanel })));
const TemplatePanel = lazy(() => import('./TemplatePanel').then(module => ({ default: module.TemplatePanel })));
const SearchPanel = lazy(() => import('./SearchPanel').then(module => ({ default: module.SearchPanel })));
const TransferPanel = lazy(() => import('./TransferPanel').then(module => ({ default: module.TransferPanel })));

type Place =
  | { id: 'profile'; prepareUser?: true }
  | { id: 'tenants' | 'privacy' | 'security' | 'portal' | 'dashboard' | 'search' | 'transfer' }
  | { id: 'organization'; view: Organization; setup?: CompanySetup }
  | { id: 'wizard'; view: SetupPage; load: number }
  | { id: 'customers'; first: CustomerPage; selected?: CustomerDetail; kind?: CustomerKind }
  | { id: 'catalog'; first: Products; selected?: ProductView }
  | { id: 'warehouses'; Panel: typeof import('./WarehousePanel').WarehousePanel; access: StockAccess; first?: WarehouseStart }
  | { id: 'periodInbox'; Panel: typeof import('./PeriodInbox').PeriodInbox; companies: CompanyMatches }
  | { id: 'ownTimes'; Panel: typeof import('./OwnTimePanel').OwnTimePanel; companies: CompanyMatches; first?: TimePage }
  | { id: 'staff'; Panel: typeof import('./StaffPanel').StaffPanel; access: StaffAccess; first?: StaffPage }
  | { id: 'calendar'; Panel: typeof import('./CalendarPanel').CalendarPanel; access: CalendarAccess; first?: CalendarPage }
  | { id: 'board'; Panel: typeof import('./BoardPanel').BoardPanel; access: BoardAccess; first?: BoardPage; dispatch?: BoardSession }
  | { id: 'resources'; Panel: typeof import('./ResourcePanel').ResourcePanel; access: ResourceAccess; first?: ResourcePage }
  | { id: 'stock'; Panel: typeof import('./StockPanel').StockPanel; access: StockAccess; first?: StockPage }
  | { id: 'purchases'; Panel: typeof import('./PurchasesPanel').PurchasesPanel; access: PurchaseAccess; first?: Board }
  | { id: 'suppliers'; Panel: typeof import('./SuppliersPanel').SuppliersPanel; index: SupplierIndex }
  | { id: 'invoices'; Panel: typeof import('./BillingPanel').BillingPanel; index: BillingIndex; first?: InvoicePage }
  | { id: 'projects'; Panel: typeof import('./ProjectPanel').ProjectPanel; first: ProjectIndex }
  | { id: 'documents'; first: DocumentPage }
  | { id: 'templates'; first: CompanyMatches }
  | { id: 'costs'; Panel: typeof import('./CalculationPanel').CalculationPanel; initial: CostWorkspace }
  | { id: 'quotes'; Panel: typeof import('./QuotePanel').QuotePanel; first: CompanyMatches; selected?: QuoteSelection; invoice?: InvoiceSession };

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
  const [drafts] = useState(() => new DraftAttempts());
  const [board] = useState(() => new BoardSessions());
  useLayoutEffect(() => () => board.invalidate(), [board]);
  const [session, setSession] = useState<Session>();
  const [accessRevision, setAccessRevision] = useState(0);
  const [account, setAccount] = useState<Account>();
  const [profile, setProfile] = useState<Profile>();
  const [rights, setRights] = useState<Access>();
  const [choices, setChoices] = useState<Choices>({ items: [], next: null });
  const [tenant, setTenant] = useState<Tenant>();
  const [newTenantPrompt, setNewTenantPrompt] = useState<string>();
  const [place, setPlace] = useState<Place>({ id: 'tenants' });
  const [busy, setBusy] = useState(false);
  const [activity, setActivity] = useState<string>();
  const [profileBusy, setProfileBusy] = useState(false);
  const [changingTheme, setChangingTheme] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const wizardLoad = useRef(0);
  const appearance = useAppearance(profile, switchTheme);
  const organization = place.id === 'organization' ? place.view : undefined;
  const setup = place.id === 'organization' ? place.setup : undefined;

  function clearSelection() {
    board.invalidate();
    setPlace({ id: 'tenants' });
    setRights(undefined);
    setTenant(undefined);
    setNewTenantPrompt(undefined);
  }

  function clear() { setNotice(''); setError(''); }

  async function switchTheme(theme: 'dark' | 'light') {
    if (!profile || busy || profileBusy || changingTheme) return;
    setChangingTheme(true);
    setError('');
    setProfile({ ...profile, theme });
    try {
      const updated = await users<Profile>('/me', 'PUT', {
        revision: profile.account.revision, displayName: profile.account.displayName, theme, density: profile.density
      });
      setProfile(current => current?.account.id === profile.account.id ? updated : current);
    } catch (reason) {
      setProfile(current => current?.account.id === profile.account.id ? profile : current);
      if (reason === 401) disconnect();
      setError(reason === 401 ? messages[401] : reason === 409
        ? 'Ihr Profil hat sich geändert. Aktualisieren Sie es und wählen Sie die Ansicht erneut.'
        : 'Ansicht konnte nicht gespeichert werden. Prüfen Sie die Verbindung.');
    } finally { setChangingTheme(false); }
  }

  function setLogin(current: Session) {
    board.invalidate();
    access.current = current.access;
    setSession(current);
  }

  async function logout() {
    if (busy) return;
    board.logout();
    drafts.clear();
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
    setAccount(undefined);
    setProfile(undefined);
    setChoices({ items: [], next: null });
    setNotice('');
    setError('');
  }

  function api<T>(path = '', method = 'GET', body?: object): Promise<T> {
    return send<T>('/tenants' + path, method, body);
  }

  function users<T>(path: string, method = 'GET', body?: object): Promise<T> {
    return send<T>('/users' + path, method, body);
  }

  async function send<T>(path: string, method = 'GET', body?: object, signal?: AbortSignal): Promise<T> {
    const response = await requestData(path, method, body, signal);
    return response.status === 204 ? undefined as T : response.json();
  }

  async function requestData(path: string, method: string, body?: object, cancellation?: AbortSignal, bearer = access.current) {
    const timeout = AbortSignal.timeout(path.includes('/documents') || path.includes('/transfers/datanorm/') ? 65000 : 12000);
    const response = await fetch(`/api/v1${path}`, {
      method, redirect: 'error', credentials: path.startsWith('/auth/sso/') ? 'same-origin' : 'omit', cache: 'no-store',
      signal: cancellation ? AbortSignal.any([timeout, cancellation]) : timeout,
      headers: { ...(bearer ? { Authorization: `Bearer ${bearer}` } : {}), 'Content-Type': 'application/json' },
      body: body && JSON.stringify(body)
    });
    if (!response.ok) throw response.status;
    return response;
  }

  async function perform(action: () => Promise<void>, success: string, invalid?: string, failure?: StockErrors,
    opening?: Destination) {
    if (busy) return;
    setBusy(true);
    setActivity(failure?.activity ?? (place.id === 'warehouses' ? 'Lagerdaten werden geladen …' : undefined));
    setError('');
    setNotice('');
    try {
      await action();
      setNotice(success);
    } catch (reason) {
      if (!account || reason === 401) disconnect();
      else if (place.id === 'privacy' && (reason === 403 || reason === 409)) {
        setError(reason === 403
          ? 'Identität oder Bestätigung ungültig. Prüfen Sie Ihr lokales Passwort und bei aktiver App einen neuen Code.'
          : 'Daten oder Umfang haben sich geändert. Fordern Sie eine neue Auskunft an.');
        return;
      } else if (place.id === 'portal' && reason !== 403) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben prüfen.') : reason === 404
          ? 'Diese Freigabe ist nicht verfügbar. Bitte laden Sie die Liste erneut.'
          : reason === 409 ? 'Der Stand hat sich geändert. Prüfen Sie die Freigabe erneut.'
          : 'Die Antwort fehlt. Prüfen Sie vor einer erneuten Abgabe den aktuellen Stand.');
        return;
      } else if ((opening ?? place.id) === 'periodInbox') {
        if (reason === 403 || reason === 404) clearSelection();
        setError(reason === 403 ? 'Bitte die Empfangsrechte und Ihre aktive Niederlassung prüfen.'
          : reason === 404 ? 'Diese Freigabe ist nicht mehr verfügbar. Bitte laden Sie die Liste neu.'
          : reason === 409 ? failure?.conflict ?? 'Bitte die Monatsstände aktualisieren.'
          : reason === 400 ? invalid ?? 'Bitte die Freigabe prüfen.'
          : failure?.interrupted ?? 'Die Liste konnte nicht geladen werden. Bitte versuchen Sie es erneut.');
        return;
      } else if ((opening ?? place.id) === 'ownTimes') {
        if (reason === 403 || reason === 404) clearSelection();
        setError(reason === 403 ? 'Prüfen Sie die Rechte für eigene Zeiten, bei Auftragszeiten auch die Projekt- und Leserechte. Ihr Konto muss genau einer aktiven Person in dieser Gesellschaft zugeordnet sein. Prüfen Sie bei Zeitkorrekturen auch die Niederlassung.'
          : reason === 404 ? 'Die Gesellschaft, Aufzeichnung, Zeitkorrektur oder der Projektbezug ist nicht mehr verfügbar.'
          : reason === 400 ? invalid ?? 'Bitte prüfen Sie die Zeitangaben.'
          : reason === 409 ? failure?.conflict ?? 'Prüfen Sie den Zeitraum und laden Sie Ihre Aufzeichnungen neu.'
          : reason === 413 ? 'Die Aufzeichnung ist zu groß. Erfassen Sie weniger Abschnitte auf einmal.'
          : failure?.interrupted ?? 'Eigene Zeiten konnten nicht geladen werden. Bitte versuchen Sie es erneut.');
        return;
      } else if (place.id === 'staff' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Personaldaten prüfen.') : reason === 409
          ? failure?.conflict ?? 'Bitte laden Sie das Verzeichnis neu.'
          : failure?.interrupted ?? 'Die Antwort fehlt. Prüfen Sie vor der Wiederholung das Verzeichnis.');
        return;
      } else if (place.id === 'calendar' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte prüfen Sie Termin, Uhrzeit und Kalender.') : reason === 409
          ? failure?.conflict ?? 'Der Termin überschneidet sich oder hat sich geändert. Laden Sie den Kalender neu.'
          : failure?.interrupted ?? 'Prüfen Sie vor der Wiederholung den Kalender.');
        return;
      } else if (place.id === 'board' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte prüfen Sie Beginn und Einsatzort.') : reason === 409
          ? failure?.conflict ?? 'Die Belegung hat sich geändert. Bitte prüfen Sie den aktuellen Stand.'
          : failure?.interrupted ?? 'Plantafel nicht erreichbar. Laden Sie den Zeitraum erneut.');
        return;
      } else if (place.id === 'resources' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Prüfen Sie Personen, Zeitraum und Mengen.') : reason === 409
          ? failure?.conflict ?? 'Die Belegung oder Freigabe hat sich geändert. Prüfen Sie die Auslastung erneut.'
          : failure?.interrupted ?? 'Antwort fehlt. Prüfen Sie den gespeicherten Stand vor einer weiteren Änderung.');
        return;
      } else if ((place.id === 'stock' || place.id === 'warehouses') && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte prüfen Sie Artikel, Einheit und Mengen.') : reason === 409
          ? failure?.conflict ?? 'Der Bestand hat sich geändert. Bitte laden Sie den Lagerartikel erneut.'
          : failure?.interrupted ?? 'Abruf unterbrochen. Versuchen Sie es erneut.');
        return;
      } else if (place.id === 'purchases' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben zur Bestellung prüfen.') : reason === 409
          ? failure?.conflict ?? 'Der Stand hat sich geändert. Aktualisieren Sie die Arbeitsliste und prüfen Sie Bedarf, Lieferant und Konditionen.'
          : failure?.interrupted ?? 'Die Antwort fehlt. Prüfen Sie vor einer Wiederholung den gespeicherten Stand in der Arbeitsliste.');
        return;
      } else if (place.id === 'suppliers' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben zum Lieferanten prüfen.') : reason === 409
          ? 'Nummer, Stand oder Zeitraum stehen im Konflikt. Prüfen Sie die Vertragslaufzeiten und laden Sie bei Bedarf den aktuellen Stand.'
          : 'Die Antwort fehlt. Prüfen Sie den gespeicherten Stand vor einem erneuten Versuch.');
        return;
      } else if (place.id === 'invoices' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Rechnungsdaten prüfen.') : reason === 409
          ? 'Der Stand hat sich geändert oder eine Voraussetzung fehlt. Bitte Rechnungen aktualisieren und Beleg prüfen.'
          : 'Die Antwort fehlt. Prüfen Sie den Stand vor einem erneuten Versuch.');
        return;
      } else if (place.id === 'projects' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte prüfen Sie Zeitraum, Beträge und Pflichtfelder.') : reason === 409
          ? 'Der Stand hat sich geändert oder eine Voraussetzung fehlt. Aktualisieren Sie die Akte und prüfen Sie die Angaben.'
          : 'Der Vorgang konnte nicht abgeschlossen werden. Bitte aktualisieren Sie die Ansicht.');
        return;
      } else if (place.id === 'quotes' && reason !== 403 && reason !== 404) {
        if (reason === unconfirmedDraft) return;
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben prüfen.') : reason === 409
          ? 'Stand, Währung oder Übersetzung prüfen. Bei parallelen Änderungen den Versionsverlauf aktualisieren.'
          : reason === 413 ? 'Dieser Entwurf ist zu umfangreich.'
          : 'Angebot konnte nicht verarbeitet werden. Versuchen Sie es erneut.');
        return;
      } else if (place.id === 'costs' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Eingaben prüfen.') : reason === 409
          ? 'Vorgaben oder Leistungsstand geändert. Öffnen Sie die Kalkulation erneut.'
          : reason === 413 ? 'Bitte den Umfang der Kalkulation reduzieren.'
          : 'Berechnung oder Abruf unterbrochen. Versuchen Sie es erneut.');
        return;
      } else if (place.id === 'transfer' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Dateiformat oder Angaben prüfen.') : reason === 409
          ? failure?.conflict ?? 'Vorschau abgelaufen oder Bestand geändert. Prüfen Sie die Datei erneut.'
          : reason === 413 ? 'Die Datei ist zu groß. Beachten Sie die Grenze im gewählten Datenprofil.'
          : failure?.interrupted ?? 'Übertragung unterbrochen. Prüfen Sie den Bestand vor einem erneuten Import.');
        return;
      } else if (place.id === 'search' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben prüfen.') : reason === 409
          ? 'Der Stand hat sich geändert. Laden Sie die Daten neu.'
          : 'Die Anfrage ist fehlgeschlagen. Prüfen Sie die Verbindung und versuchen Sie es erneut.');
        return;
      } else if (place.id === 'templates' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben prüfen.') : reason === 409
          ? 'Die Vorlage oder ihre Daten haben sich geändert. Laden Sie die aktuelle Fassung neu.'
          : 'Die Ausgabe ist nicht verfügbar. Versuchen Sie es später erneut.');
        return;
      } else if (place.id === 'documents' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte prüfen Sie die Angaben und das Belegdatum.') : reason === 409
          ? 'Der Stand hat sich geändert oder die Nummer ist bereits vergeben. Laden Sie die Mappe erneut.'
          : reason === 413 ? 'Diese Datei ist größer als 4 MiB.'
          : reason === 503 ? 'Der Speicher oder Prüfdienst ist nicht verfügbar. Versuchen Sie es später erneut.'
          : 'Übertragung unterbrochen. Prüfen Sie vor einer Wiederholung die Mappe und die gesperrten Uploads.');
        return;
      } else if (place.id === 'catalog' && reason !== 403) {
        setError(reason === 400 ? (invalid ?? 'Bitte prüfen Sie die Eingabe.') : reason === 404
          ? 'Kein Treffer im aktuellen Zugriff. Prüfen Sie Nummer, Codeart oder Freigabe.'
          : reason === 409 ? 'Die Nummer ist belegt, die Zuordnung ist unzulässig oder der Stand hat sich geändert. Prüfen Sie die Freigabe und aktualisieren Sie die Daten.'
          : reason === 413 ? 'Die Datei ist zu groß. Wählen Sie eine Datei bis 512 KiB.'
          : 'Anfrage fehlgeschlagen. Prüfen Sie die Verbindung und den gespeicherten Stand.');
        return;
      } else if (place.id === 'customers' && reason !== 403 && reason !== 404) {
        setError(reason === 400 ? (invalid ?? 'Bitte die Angaben prüfen.') : reason === 409
          ? 'Die Kundennummer oder Bezeichnung ist belegt, ein Zeitraum überschneidet sich oder der Stand hat sich geändert. Prüfen Sie die Eingabe und aktualisieren Sie das Profil.'
          : 'Anfrage fehlgeschlagen. Prüfen Sie die Verbindung und den gespeicherten Stand.');
        return;
      } else if (place.id === 'wizard' && (reason === 400 || reason === 409 || reason === 503)) {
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
    } finally { setBusy(false); setActivity(undefined); }
  }

  const verifiedActor = account?.userId === profile?.account.id ? account?.userId : undefined;

  function show(view: Tenant, selection?: ReturnType<BoardSessions['observation']>) {
    if (selection) {
      if (!selection.observeTenant(view.id, verifiedActor)) return false;
    } else board.invalidate();
    if (verifiedActor) drafts.select(verifiedActor, view.id);
    setTenant(view);
    setChoices(current => {
      const choice = { id: view.id, name: view.name };
      const found = current.items.some(item => item.id === view.id);
      return { ...current, items: found ? current.items.map(item => item.id === view.id ? choice : item)
        : [choice, ...current.items] };
    });
    return true;
  }

  async function choose(id: string) {
    const selection = board.observation(access);
    const [view, allowed] = await Promise.all([api<Tenant>('/' + id), api<Access>('/' + id + '/workspace')]);
    if (view.id !== id || !show(view, selection)) return false;
    setRights(allowed);
    return true;
  }

  async function identify() {
    const identity = board.observation(access);
    const current = await api<Account>();
    if (!identity.current()) return;
    const [me, page] = await Promise.all([users<Profile>('/me'), api<Choices>('/choices')]);
    if (!identity.current()) return;
    identity.observeActor(current.userId, me.account?.id);
    if (current.userId && current.userId === me.account?.id) drafts.identify(current.userId);
    setChoices(page);
    setProfile(me);
    setAccount(current);
    return current;
  }

  function refresh(id?: string) {
    clearSelection();
    setChoices({ items: [], next: null });
    void perform(async () => {
      const current = await identify();
      if (id && current?.tenantIds.includes(id)) await choose(id);
    }, 'Zugehörigkeiten aktualisiert.');
  }

  function select(id: string) {
    clearSelection();
    clear();
    if (id) void perform(async () => {
      if (await choose(id)) setPlace({ id: 'dashboard' });
    }, 'Mandant gewechselt.');
    else refresh();
  }

  function more() {
    if (!choices.next) return;
    void perform(async () => {
      const page = await api<Choices>('/choices?after=' + choices.next);
      const known = new Set(choices.items.map(item => item.id));
      setChoices({ ...page, items: [...choices.items, ...page.items.filter(item => !known.has(item.id))] });
    }, 'Weitere Mandanten geladen.');
  }

  // The create callback belongs to the form that initiated the request.
  const creation = board.observation(access);
  async function created(view: Tenant) {
    if (!show(view, creation)) return;
    setAccount(current => current && { ...current, tenantIds: [...new Set([...current.tenantIds, view.id])] });
    setRights(await api<Access>('/' + view.id + '/workspace'));
    setNewTenantPrompt(view.canManage ? view.id : undefined);
  }

  async function enter(current: Session) {
    setLogin(current);
    await identify();
  }

  function signIn(mode: Mode, values: FormData) {
    board.invalidate();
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
    board.invalidate();
    setSession(undefined);
    access.current = String(new FormData(event.currentTarget).get('access')).trim();
    event.currentTarget.reset();
    refresh();
  }

  async function readScoped<T>(path: string, signal: AbortSignal, body?: object): Promise<T> {
    if (!tenant) throw 404;
    const response = await requestData('/tenants/' + tenant.id + path, body ? 'POST' : 'GET', body, signal);
    return response.json();
  }

  function unavailable(reason: number) {
    if (reason === 401) disconnect();
    else clearSelection();
    setError(messages[reason]);
  }

  function structure({ path, method, data, notice }: OrganizationRequest) {
    if (!tenant) return;
    const url = '/' + tenant.id + '/organization' + path;
    const body = method === 'GET' ? undefined : { ...data, revision: organization?.revision };
    void perform(async () => setPlace({ id: 'organization', view: await api<Organization>(url, method, body) }), notice);
  }

  function openSettings(companyId: string) {
    if (!tenant?.canManage || !organization || organization.selected?.id !== companyId) return;
    void perform(async () => {
      const current = await api<CompanySetup>('/' + tenant.id + '/organization/companies/' + companyId + '/configuration');
      setPlace({ id: 'organization', view: organization, setup: current });
    }, 'Unternehmenskonfiguration geladen.');
  }

  function openWizardCompany(companyId: string, configuration = false) {
    if (!tenant?.canManage || busy) return;
    void perform(async () => {
      const path = '/' + tenant.id + '/organization/companies/' + companyId;
      const view = await api<Organization>(path);
      if (view.selected?.id !== companyId) throw 404;
      const setup = configuration ? await api<CompanySetup>(path + '/configuration') : undefined;
      if (setup && setup.companyId !== companyId) throw 404;
      setPlace({ id: 'organization', view, setup });
    }, 'Gesellschaft geladen.');
  }

  async function scoped<T>(path: string, method = 'GET', body?: object, signal?: AbortSignal): Promise<T> {
    if (!tenant) throw 404;
    return send('/tenants/' + tenant.id + path, method, body, signal);
  }

  async function file(path: string) {
    if (!tenant) throw 404;
    return (await requestData('/tenants/' + tenant.id + path, 'GET')).blob();
  }

  function prepareUser() {
    if (busy || profileBusy || changingTheme || !profile?.canManageUsers) return;
    board.invalidate();
    clear();
    setPlace({ id: 'profile', prepareUser: true });
  }

  function open(id: Destination, jump?: Jump) {
    if (busy || profileBusy) return;
    board.invalidate();
    clear();
    if (id === 'tenants') { refresh(tenant?.id); return; }
    if (id === 'profile' || id === 'security' || id === 'portal') { setPlace({ id }); return; }
    if (!tenant) return;
    const companyList = () => scoped<CompanyMatches>('/organization/search', 'POST', { query: '' });
    switch (id) {
      case 'organization':
        structure({ path: '', method: 'GET', notice: 'Unternehmensstruktur geladen.' });
        break;
      case 'wizard':
        setNewTenantPrompt(undefined);
        if (tenant.canManage) void perform(async () => {
          const view = await scoped<SetupPage>('/setup');
          setPlace({ id, view, load: ++wizardLoad.current });
        }, 'Einrichtung geladen.');
        break;
      case 'customers':
        void perform(async () => {
          const target = jump?.area === id ? jump : undefined;
          const first = await scoped<CustomerPage>('/crm/customers/search', 'POST', { kind: target?.kind });
          const selected = target?.customerId ? await scoped<CustomerDetail>('/crm/customers/' + target.customerId) : undefined;
          setPlace({ id, first, selected, kind: target?.kind });
        }, 'Kundenliste geladen.');
        break;
      case 'catalog':
        void perform(async () => setPlace({ id, first: await scoped<Products>('/catalog/products/search', 'POST', {}) }),
          'Artikelliste geladen.');
        break;
      case 'documents':
        void perform(async () => setPlace({ id, first: await scoped<DocumentPage>('/documents') }), 'Dokumente geladen.');
        break;
      case 'templates':
        void perform(async () => setPlace({ id, first: await companyList() }), 'Gesellschaften geladen.');
        break;
      case 'costs':
        void perform(async () => {
          const [{ CalculationPanel }, initial] = await Promise.all([
            import('./CalculationPanel'), scoped<CostWorkspace>('/sales/cost-policy'),
          ]);
          setPlace({ id, Panel: CalculationPanel, initial });
        }, 'Kalkulation geladen.');
        break;
      case 'projects':
        void perform(async () => {
          const [{ ProjectPanel }, first] = await Promise.all([import('./ProjectPanel'),
            scoped<ProjectIndex>('/projects/overview' + (rights?.projects ? '' : '?orders=true'))]);
          setPlace({ id, Panel: ProjectPanel, first });
        }, 'Verzeichnis geladen.');
        break;
      case 'warehouses':
        void perform(async () => {
          const [{ WarehousePanel }, access] = await Promise.all([
            import('./WarehousePanel'), scoped<StockAccess>('/inventory/access')]);
          const target = jump?.area === id ? jump : undefined;
          const company = target?.company ?? (access.companies.length === 1 ? access.companies[0].id : undefined);
          const path = '/inventory/companies/' + company + '/warehouses';
          const first = company ? { company, index: await scoped<WarehouseIndex>(path),
            view: target ? await scoped<WarehouseView>(path + '/' + target.warehouse) : undefined } : undefined;
          setPlace({ id, Panel: WarehousePanel, access, first });
        }, 'Lager geladen.');
        break;
      case 'periodInbox':
        void perform(async () => {
          const [{ PeriodInbox }, companies] = await Promise.all([import('./PeriodInbox'), companyList()]);
          setPlace({ id, Panel: PeriodInbox, companies });
        }, 'Zeiteingang geöffnet.', undefined, undefined, id);
        return;
      case 'ownTimes':
        void perform(async () => {
          const [{ OwnTimePanel }, { ownTimesPath }, companies] = await Promise.all([
            import('./OwnTimePanel'), import('./ownTimes'), companyList()]);
          const first = companies.items.length === 1 && !companies.next
            ? await scoped<TimePage>(ownTimesPath(companies.items[0].id)) : undefined;
          setPlace({ id, Panel: OwnTimePanel, companies, first });
        }, 'Eigene Zeiten geladen.', undefined, undefined, id);
        break;
      case 'staff':
        void perform(async () => {
          const [{ StaffPanel }, access] = await Promise.all([
            import('./StaffPanel'), scoped<StaffAccess>('/personnel/access')]);
          const first = access.companies.length === 1
            ? await scoped<StaffPage>('/personnel/companies/' + access.companies[0].id + '/employees') : undefined;
          setPlace({ id, Panel: StaffPanel, access, first });
        }, 'Verzeichnis geladen.');
        break;
      case 'calendar':
        void perform(async () => {
          const [{ CalendarPanel }, access] = await Promise.all([
            import('./CalendarPanel'), scoped<CalendarAccess>('/scheduling/access')]);
          const first = access.companies.length === 1
            ? await scoped<CalendarPage>('/scheduling/companies/' + access.companies[0].id + '/appointments') : undefined;
          setPlace({ id, Panel: CalendarPanel, access, first });
        }, 'Kalender geladen.');
        break;
      case 'board':
        void perform(async () => {
          const current = session?.access === access.current ? session : undefined;
          const dispatch = board.capture(current, tenant, account, profile?.account.id, rights, requestData, () => {
            disconnect();
            setError(messages[401]);
          });
          const [{ BoardPanel }, boardAccess] = await Promise.all([
            import('./BoardPanel'), scoped<BoardAccess>('/scheduling/access')]);
          if (dispatch && !dispatch.current()) return;
          const first = boardAccess.companies.length === 1
            ? await scoped<BoardPage>((await import('./board')).boardUrl(boardAccess.companies[0].id)) : undefined;
          if (dispatch && !dispatch.current()) return;
          setPlace({ id, Panel: BoardPanel, access: boardAccess, first, dispatch });
        }, 'Plantafel geladen.');
        break;
      case 'resources':
        void perform(async () => {
          const [{ ResourcePanel }, access] = await Promise.all([
            import('./ResourcePanel'), scoped<ResourceAccess>('/scheduling/resources/access')]);
          const first = access.companies.length === 1
            ? await scoped<ResourcePage>('/scheduling/companies/' + access.companies[0].id + '/resources') : undefined;
          setPlace({ id, Panel: ResourcePanel, access, first });
        }, 'Ressourcen geladen.');
        break;
      case 'stock':
        void perform(async () => {
          const [{ StockPanel }, access] = await Promise.all([
            import('./StockPanel'), scoped<StockAccess>('/inventory/access')]);
          const first = access.companies.length === 1
            ? await scoped<StockPage>('/inventory/companies/' + access.companies[0].id + '/levels') : undefined;
          setPlace({ id, Panel: StockPanel, access, first });
        }, 'Bestände geladen.');
        break;
      case 'purchases':
        void perform(async () => {
          const [{ PurchasesPanel }, access] = await Promise.all([
            import('./PurchasesPanel'), scoped<PurchaseAccess>('/purchasing/access')]);
          const first = access.companies.length === 1
            ? await scoped<Board>('/purchasing/companies/' + access.companies[0].id + '/board') : undefined;
          setPlace({ id, Panel: PurchasesPanel, access, first });
        }, 'Bestellungen geladen.');
        break;
      case 'suppliers':
        void perform(async () => {
          const [{ SuppliersPanel }, index] = await Promise.all([
            import('./SuppliersPanel'), scoped<SupplierIndex>('/purchasing/suppliers')]);
          setPlace({ id, Panel: SuppliersPanel, index });
        }, 'Lieferanten geladen.');
        break;
      case 'invoices':
        void perform(async () => {
          const [{ BillingPanel }, index] = await Promise.all([import('./BillingPanel'), scoped<BillingIndex>('/billing')]);
          const first = index.companies.length === 1 ? await scoped<InvoicePage>(companyPath(index.companies[0].id)) : undefined;
          setPlace({ id, Panel: BillingPanel, index, first });
        }, 'Rechnungen geladen.');
        break;
      case 'quotes':
        void perform(async () => {
          const generation = board.observation(access);
          const deadline = session && Math.min(Date.parse(session.expiresAt), Date.parse(session.absoluteEnd));
          const invoice = session?.sessionId && session.access === access.current && verifiedActor &&
            account?.tenantIds.includes(tenant.id) && rights?.orders && rights.quotes && rights.invoices &&
            deadline && Number.isFinite(deadline) && deadline > Date.now()
            ? { actor: verifiedActor, tenant: tenant.id, drafts, deadline, current: () => generation.current() && Date.now() < deadline } : undefined;
          const [{ QuotePanel }, first] = await Promise.all([import('./QuotePanel'), companyList()]);
          let selected: QuoteSelection | undefined;
          if (jump?.area === 'quotes') {
            const { company, quote } = jump;
            const key = '?companyId=' + company.id;
            const rows = await scoped<QuoteList>('/sales/quotes' + key);
            const detail = quote ? await scoped<Quote>('/sales/quotes/' + quote.id + key + '&revision=' + quote.revision) : undefined;
            if (quote && (detail?.id !== quote.id || detail.revision !== quote.revision || detail.companyId !== company.id)) throw 409;
            selected = { company, rows, detail };
          }
          if (generation.current()) setPlace({ id, Panel: QuotePanel, first, selected, invoice });
        }, 'Angebote geladen.');
        break;
      default: setPlace({ id });
    }
  }

  const feedback = <Feedback busy={busy} activity={activity} error={error} notice={notice} />;
  if (!account || !profile) return <AccessPage appearance={appearance} busy={busy} connect={connect} feedback={feedback}>
    <ExternalPanel api={send} run={perform} busy={busy} enter={enter} signIn={signIn} />
  </AccessPage>;

  const controls = { api: scoped, file, run: perform, busy, clear };
  const id = place.id;
  const showTitle = id !== 'tenants' && id !== 'dashboard' && id !== 'profile';
  const inlineFeedback = id === 'periodInbox' || id === 'ownTimes' || id === 'resources' || id === 'board' || id === 'calendar' || id === 'staff' || id === 'invoices' || id === 'suppliers' || id === 'purchases' || id === 'stock' || id === 'warehouses';
  const refreshable = id === 'organization' || id === 'wizard';
  const subtitle = setup && organization?.selected ? organization.selected.name + ' · Stand ' + setup.revision :
    organization && tenant ? 'Stand ' + organization.revision + ' · ' + (tenant.canManage ? 'Verwaltung' :
      tenant.canEditGroups ? 'Gruppen bearbeiten' : 'Lesezugriff') : undefined;
  const companyId = organization?.selected?.id;
  function refreshView() {
    if (setup && companyId) openSettings(companyId);
    else open(id);
  }

  const navigationBusy = busy || profileBusy || changingTheme;
  return <Shell current={id} user={profile.account.displayName} busy={navigationBusy} platform={profile.canManageUsers}
    appearance={appearance} choices={choices} select={select} tenant={tenant} access={rights}
    session={Boolean(session)} open={open} logout={logout}>
    {showTitle && <header className="area-heading" data-inline-feedback={inlineFeedback || undefined}>
      <div><h1>{setup ? 'Unternehmenskonfiguration' : titles[id]}</h1>{subtitle && <p>{subtitle}</p>}</div>
      {inlineFeedback && feedback}
      {refreshable && <div className="toolbar">
        {setup && <button type="button" className="craft-link" disabled={busy} onClick={() => structure({
          path: '/companies/' + companyId, method: 'GET', notice: 'Gesellschaft geladen.'
        })}>Zur Gesellschaft</button>}
        <button type="button" className="craft-action" disabled={busy} onClick={refreshView}>
          <RefreshCw size={17} aria-hidden="true" />Aktualisieren
        </button>
      </div>}
    </header>}
    {!inlineFeedback && (id !== 'profile' || error) && feedback}
    {place.id === 'profile' && <UserPanel key={place.prepareUser ? 'prepare-user' : 'profile'} profile={profile}
      setProfile={setProfile} api={users} initialCreate={place.prepareUser}
      tenant={tenant} openTenant={() => open('tenants')}
      addMember={tenant?.canManage ? async userId => {
        const view = await api<Tenant>('/' + tenant.id + '/members/' + encodeURIComponent(userId) +
          '?revision=' + tenant.revision, 'PUT');
        if (view.id !== tenant.id || !view.canManage || !view.members.includes(userId)) throw 409;
        show(view);
      } : undefined}
      lock={setProfileBusy} disabled={busy || changingTheme} expired={disconnect} />}
    {id === 'portal' && session && <PortalPanel key={session.sessionId} api={send} run={perform} busy={busy}
      file={async path => (await requestData(path, 'GET')).blob()} />}
    {id === 'security' && <>
      {session && <div className="work-pair">
        <FactorPanel api={send} run={perform} busy={busy} retired={() => setAccessRevision(n => n + 1)} />
        <DevicePanel key={accessRevision} api={send} run={perform} busy={busy} current={session} onRenew={setLogin} />
      </div>}
      {profile.canManageUsers && <div className="settings-access">
        <NetworkRules api={send} run={perform} busy={busy} />
        <AuditPanel api={send} run={perform} busy={busy} />
      </div>}
    </>}
    {(id === 'tenants' || id === 'dashboard') && tenant?.canManage &&
      <TenantOnboardingInvitation tenant={tenant} justCreated={id === 'tenants' && newTenantPrompt === tenant.id}
        busy={busy} start={() => open('wizard')} later={() => setNewTenantPrompt(undefined)} />}
    {id === 'tenants' && <TenantAdministration personal={!!session} account={account} displayName={profile.account.displayName}
      tenant={tenant} revision={accessRevision} choices={choices} created={created} update={show}
      platformUsers={profile.canManageUsers} prepareUser={prepareUser}
      refresh={() => refresh(tenant?.id)} select={select} more={more} send={send} api={api} run={perform} busy={busy} />}
    {tenant && <Suspense fallback={<p>Bereich wird geladen …</p>}>
      {id === 'dashboard' && rights && <Dashboard key={tenant.id} tenant={tenant} access={rights} busy={navigationBusy}
        user={profile.account.displayName} open={open} read={readScoped} unavailable={unavailable} />}
      {session && id === 'privacy' && <PrivacyPanel run={perform} busy={busy}
        api={(path, method, data) => scoped('/privacy' + path, method, data)} />}
      {place.id === 'wizard' && <Fragment key={'wizard:' + place.load}><SetupWizard view={place.view}
        setView={view => setPlace({ ...place, view })} run={perform} busy={busy} leave={() => open('dashboard')}
        api={(path, method, data) => scoped('/setup' + path, method, data)}
        open={company => structure({ path: company ? '/companies/' + company : '', method: 'GET',
          notice: 'Unternehmensstruktur geladen.' })} />
        {(place.view.step === 'completed' || place.view.step === 'existing') && tenant.canManage &&
          <SetupChecklist tenant={tenant} view={place.view} busy={busy}
            platformUsers={profile.canManageUsers} prepareUser={prepareUser} read={readScoped} unavailable={unavailable} updateAccess={setRights}
            openArea={open} openCompany={openWizardCompany} leave={() => open('dashboard')} />}
      </Fragment>}
      {place.id === 'organization' && (place.setup && companyId
        ? <>
          {tenant.canManage && place.view.selected && <NumberSeriesOverview key={tenant.id + ':' + account.userId + ':' + companyId + ':' + place.setup.revision + ':' + accessRevision}
            view={place.setup} company={place.view.selected} access={rights} api={scoped} run={perform} busy={busy} />}
          <CompanySettingsPanel view={place.setup} setView={view => setPlace({ ...place, setup: view })} run={perform}
            busy={busy} api={(path, method, data) => scoped('/organization/companies/' + companyId + '/configuration' + path, method, data)} />
          </>
        : <OrganizationPanel key={place.view.revision + ':' + (companyId ?? '')}
            view={place.view} canManage={tenant.canManage} canEditGroups={tenant.canEditGroups} openSettings={openSettings}
            api={(path, method, data) => scoped('/organization' + path, method, data)} run={perform}
            busy={busy} request={structure} clearMessage={clear} />)}
      {place.id === 'projects' && <place.Panel {...controls} first={place.first} actor={account.userId}
        invoiceScope={rights?.orders && rights.quotes && rights.invoices ? tenant.id + ':' + account.userId + ':' + accessRevision : undefined}
        documents={!!rights?.documents} calculations={!!rights?.costSources} />}
      {place.id === 'warehouses' && <place.Panel key={tenant.id} {...controls} access={place.access} first={place.first} />}
      {place.id === 'periodInbox' && <place.Panel key={tenant.id} {...controls} companies={place.companies}
        payroll={!!rights?.payrollPeriods} projects={!!rights?.projectPeriods} />}
      {place.id === 'ownTimes' && <place.Panel key={tenant.id} {...controls} companies={place.companies} first={place.first} />}
      {place.id === 'staff' && <place.Panel key={tenant.id} {...controls} access={place.access} first={place.first} />}
      {place.id === 'calendar' && <place.Panel key={tenant.id} {...controls} access={place.access} first={place.first} />}
      {place.id === 'board' && <place.Panel key={tenant.id + ':' + place.dispatch?.generation}
        {...controls} access={place.access} first={place.first} dispatch={place.dispatch} />}
      {place.id === 'resources' && <place.Panel key={tenant.id} {...controls} access={place.access} first={place.first} />}
      {place.id === 'stock' && <place.Panel key={tenant.id} {...controls} access={place.access} first={place.first}
        showWarehouse={(company, warehouse) => open('warehouses', { area: 'warehouses', company, warehouse })} />}
      {place.id === 'purchases' && <place.Panel key={tenant.id} {...controls} access={place.access} first={place.first} />}
      {place.id === 'suppliers' && <place.Panel key={tenant.id} {...controls} index={place.index} />}
      {place.id === 'invoices' && <place.Panel {...controls} index={place.index} first={place.first}
        actor={account.userId} orders={!!rights?.orders} />}
      {place.id === 'quotes' && <place.Panel {...controls} first={place.first} selected={place.selected} invoice={place.invoice} />}
      {place.id === 'costs' && <place.Panel {...controls} initial={place.initial} />}
      {id === 'transfer' && tenant.canManage && <TransferPanel run={perform} busy={busy} clear={clear}
        previewPrices={(profile, data, signal) => readScoped('/transfers/' + profile + '/preview', signal, data)}
        registry={scoped} showArticle={number => void perform(async () => {
          const [first, selected] = await Promise.all([
            scoped<Products>('/catalog/products/search', 'POST', {}), findArticle(scoped, number)
          ]);
          setPlace({ id: 'catalog', first, selected });
        }, 'Artikel geladen.')}
        download={body => requestData('/tenants/' + tenant.id + '/transfers/export', 'POST', body)}
        api={(path, method, data) => scoped('/transfers' + path, method, data)} />}
      {id === 'search' && <SearchPanel {...controls} members={tenant.members.filter(other => other !== account.userId)} />}
      {place.id === 'templates' && <TemplatePanel {...controls} first={place.first}
        pdf={async (path, data) => (await requestData('/tenants/' + tenant.id + path, 'POST', data)).blob()} />}
      {place.id === 'documents' && <DocumentPanel {...controls} first={place.first}
        members={tenant.members.filter(other => other !== account.userId)} />}
      {place.id === 'catalog' && <CatalogPanel key={tenant.id + ':' + account.userId + ':' + accessRevision} {...controls} first={place.first} selected={place.selected} />}
      {place.id === 'customers' && <CustomersPanel key={tenant.id + ':' + account.userId + ':' + accessRevision} {...controls} first={place.first} selected={place.selected}
        projectAccess={rights?.projects && rights.customers ? { actor: account.userId,
          documents: rights.documents, calculations: rights.costSources } : undefined}
        kind={place.kind} preview={scoped} api={(path, method, data) => scoped('/crm' + path, method, data)} />}
    </Suspense>}
  </Shell>;
}
