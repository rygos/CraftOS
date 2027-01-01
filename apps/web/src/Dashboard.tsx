import { useEffect, useEffectEvent, useState } from 'react';
import { ArrowUpRight, BellRing, Building2, CalendarDays, CalendarRange, ChevronDown, ChevronLeft, ChevronRight,
  Clock3, FolderOpen, HardHat, RefreshCw, type LucideIcon } from 'lucide-react';
import { Comparison } from './Comparison';
import { CustomersByKind, Indicators, MyFollowUps, RecentQuotes } from './DashboardWidgets';
import { formatDay, inSixDays, quoteActivationHint, quoteAvailability, type QuoteOverview, type CustomerCount, type Upcoming } from './dashboard';
import type { QuoteRow } from './quotes';
import { today } from './sales';
import type { CompanyMatches } from './templates';
import { titles, type Access, type Destination, type Jump, type Tenant } from './workspace';

type Props = {
  tenant: Tenant; access: Access; busy: boolean; user: string;
  open: (id: Destination, jump?: Jump) => void;
  read: <T>(path: string, signal: AbortSignal, body?: object) => Promise<T>;
  unavailable: (reason: number) => void;
};
type Load<T> = { key: string; data?: T; failed?: boolean };

function useResource<T>({ read, unavailable }: Props, version: number, path?: string, after?: string) {
  const [result, setResult] = useState<Load<T>>();
  const request = useEffectEvent(read);
  const denied = useEffectEvent(unavailable);
  const key = path ? JSON.stringify([path, version, after]) : undefined;
  useEffect(() => {
    if (!key || !path) return;
    const controller = new AbortController();
    const { signal } = controller;
    const body = path === '/organization/search' ? { query: '', after } : undefined;
    request<T>(path, signal, body).then(data => {
      if (!signal.aborted) setResult({ key, data });
    }).catch((reason: unknown) => {
      if (signal.aborted) return;
      if (reason === 401 || reason === 403 || reason === 404) denied(reason);
      else setResult({ key, failed: true });
    });
    return () => controller.abort();
  }, [key, path, after]);
  return result && result.key === key ? result : undefined;
}

function greeting() {
  const hour = new Date().getHours();
  return hour < 5 || hour >= 18 ? 'Guten Abend' : hour < 11 ? 'Guten Morgen' : 'Guten Tag';
}

function Shortcuts({ access, busy, open, hasFollowUps }: Pick<Props, 'access' | 'busy' | 'open'> & {
  hasFollowUps: boolean;
}) {
  const links: { id: Destination; icon: LucideIcon; label?: string }[] = [];
  if (access.projects || access.orders) {
    const label = access.projects ? (access.orders ? 'Projekte & Aufträge' : 'Projektakten') : 'Aufträge';
    links.push({ id: 'projects', icon: HardHat, label });
  }
  if (access.board) links.push({ id: 'board', icon: CalendarRange });
  if (access.ownTimes) links.push({ id: 'ownTimes', icon: Clock3 });
  if (access.calendar) links.push({ id: 'calendar', icon: CalendarDays });
  if (access.documents) links.push({ id: 'documents', icon: FolderOpen });
  if (!links.length && !hasFollowUps) return null;
  return <nav className="dashboard-actions" aria-label="Schnellzugriff">
    {links.map(({ id, icon: Icon, label }) =>
      <button key={id} type="button" className="craft-action" disabled={busy} onClick={() => open(id)}>
        <Icon size={18} aria-hidden="true" />
        <span>{label ?? titles[id]}<span className="sr-only"> öffnen</span></span>
      </button>)}
    {hasFollowUps && <button id="due-shortcut" type="button" className="craft-action" disabled={busy} onClick={() => {
      const title = document.getElementById('due-title');
      title?.scrollIntoView({ block: 'start' });
      title?.focus();
    }}>
      <BellRing size={18} aria-hidden="true" />
      <span>Zu meinen Wiedervorlagen</span>
    </button>}
  </nav>;
}

export function Dashboard(props: Props) {
  const { user, access, tenant, open, busy } = props;
  const [{ through, version }, setRequest] = useState(() => ({ through: today(), version: 0 }));
  const reload = () => setRequest(previous => ({ through: today(), version: previous.version + 1 }));
  const [selected, setSelected] = useState('');
  const [cursors, setCursors] = useState<string[]>([]);
  const companies = useResource<CompanyMatches>(props, version, access.quotes ? '/organization/search' : undefined, cursors.at(-1));
  const options = companies?.data;
  const company = options?.items.find(c => c.id === selected) ?? options?.items[0];
  const availability = useResource<{ enabled: boolean }>(props, version, company ? quoteAvailability(company.id) : undefined);
  const quotes = useResource<QuoteOverview>(props, version, company && availability?.data?.enabled ?
    '/sales/quotes/overview?through=' + through + '&companyId=' + company.id : undefined);
  const customers = useResource<CustomerCount[]>(props, version, access.customers ? '/crm/customers/summary' : undefined);
  const due = useResource<Upcoming>(props, version, access.pipeline ? '/crm/leads/upcoming?through=' + inSixDays(through) : undefined);
  const failed = [companies, customers, due, availability, quotes].some(r => r?.failed);
  const loading = (access.quotes && !companies) || (company && !availability) ||
    (availability?.data?.enabled && !quotes) ||
    (access.customers && !customers) || (access.pipeline && !due);
  const overview = quotes?.data;
  function show(row?: QuoteRow) {
    if (company) open('quotes', { area: 'quotes', company, quote: row });
  }
  return <div className="dashboard">
    <header className="area-heading">
      <div>
        <h1>{greeting()}, {user}</h1>
        <p>{formatDay(through, { weekday: 'long', year: 'numeric', month: 'long', day: 'numeric' })}</p>
      </div>
      <div className="dashboard-actions">
        {company && <div className="dashboard-context">
          {cursors.length > 0 && <button type="button" className="icon-action" disabled={busy} aria-label="Vorherige Gesellschaften"
            onClick={() => { setSelected(''); setCursors(cursors.slice(0, -1)); }}><ChevronLeft size={16} aria-hidden="true" /></button>}
          <label className="company-control">
            <Building2 size={17} aria-hidden="true" />
            <select aria-label="Gesellschaft für Angebote" value={company.id} disabled={busy}
              onChange={event => setSelected(event.target.value)}>
              {options?.items.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
            <ChevronDown size={16} aria-hidden="true" />
          </label>
          {options?.next && <button type="button" className="icon-action" disabled={busy} aria-label="Weitere Gesellschaften"
            onClick={() => { if (options.next) { setSelected(''); setCursors([...cursors, options.next]); } }}>
            <ChevronRight size={16} aria-hidden="true" />
          </button>}
        </div>}
        <button type="button" className="icon-action" title="Übersicht aktualisieren" disabled={busy}
          aria-label="Übersicht aktualisieren" onClick={reload}><RefreshCw size={17} aria-hidden="true" /></button>
        {company && availability?.data?.enabled ? <button type="button" className="craft-action primary" disabled={busy} onClick={() => show()}>
          Angebote öffnen <ArrowUpRight size={18} aria-hidden="true" />
        </button> : access.customers ? <button type="button" className="craft-action primary" disabled={busy} onClick={() => open('customers')}>
          Kunden öffnen <ArrowUpRight size={18} aria-hidden="true" />
        </button> : null}
      </div>
    </header>
    <Shortcuts access={access} busy={busy} open={open} hasFollowUps={!!due?.data?.items.length} />
    {failed && <div className="feedback" role="alert">
      Die Übersicht konnte nicht vollständig geladen werden.
      <button type="button" className="craft-link" disabled={busy} onClick={reload}>Erneut versuchen</button>
    </div>}
    {loading && <p className="dashboard-loading" aria-live="polite">Übersicht wird geladen …</p>}
    {availability?.data?.enabled === false && <section className="craft-panel dashboard-start">
      <div><h2>Angebote sind deaktiviert</h2><p>{quoteActivationHint}</p></div>
      {tenant.canManage && <button type="button" className="craft-action" disabled={busy}
        onClick={() => open('organization')}>Unternehmensstruktur öffnen</button>}
    </section>}
    {options?.items.length === 0 && <section className="craft-panel dashboard-start">
      <div><h2>Gesellschaft für Angebote</h2>
        <p>{tenant.canManage ? 'Richten Sie Ihre erste Gesellschaft ein, um mit Angeboten zu arbeiten.'
          : 'Für Ihr Konto ist noch keine Gesellschaft verfügbar.'}</p>
      </div>
      {tenant.canManage && <button type="button" className="craft-action" disabled={busy} onClick={() => open('wizard')}>Einrichtung öffnen</button>}
    </section>}
    {!access.quotes && !access.customers && <section className="craft-panel dashboard-start">
      <div><h2>{tenant.name}</h2><p>Ihre freigegebenen Bereiche finden Sie in der Navigation.</p></div>
      <button type="button" className="craft-action primary" disabled={busy} onClick={() => open('organization')}>
        Struktur anzeigen <ArrowUpRight size={18} aria-hidden="true" />
      </button>
    </section>}
    {access.quotes && <div className="dashboard-top">
      {overview && <Indicators overview={overview} through={through} queue={due?.data} />}
      <Comparison overview={overview} through={through} />
    </div>}
    {(overview || customers?.data) && <div className="dashboard-middle">
      {overview && <RecentQuotes recent={overview.recent} through={through} show={show} busy={busy} />}
      {customers?.data && <CustomersByKind items={customers.data} busy={busy}
        show={kind => open('customers', { area: 'customers', kind })} />}
    </div>}
    {due?.data && <MyFollowUps queue={due.data} through={through} busy={busy}
      show={customerId => open('customers', { area: 'customers', customerId })} />}
  </div>;
}
