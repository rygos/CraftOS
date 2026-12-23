import { useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import { ArrowLeftRight, Building2, HardHat, ChevronDown, ClipboardList, Clock3, Inbox, ContactRound, Files, FileText, FolderOpen,
  KeyRound, LayoutDashboard, LogOut, Menu, Network, Package, PanelLeftClose, PanelLeftOpen, Search,
  Settings2, ShieldCheck, UserRoundCheck, X, Calculator, ReceiptText, Truck, ShoppingCart, PackageSearch, Warehouse, UsersRound, CalendarDays, CalendarRange, Boxes, type LucideIcon } from 'lucide-react';
import { AppearanceSwitch, type useAppearance } from './Appearance';
import { Wordmark } from './Brand';
import { choiceName, initials, titles, type Access, type Choices, type Destination, type Tenant } from './workspace';

type Link = { id: Destination; icon: LucideIcon; label?: string };
type Section = { name?: string; planning?: boolean; links: Link[] };
type Options = {
  current: Destination; tenant?: Tenant; access?: Access; session: boolean; platform: boolean;
};
type ShellProps = Options & {
  user: string; choices: Choices; busy: boolean;
  appearance: ReturnType<typeof useAppearance>;
  select: (id: string) => void; open: (id: Destination) => void; logout: () => void;
  children: ReactNode;
};

function navigation({ access, tenant, session, platform }: Options) {
  const groups: Section[] = [];
  if (tenant) {
    groups.push({ links: [{ id: 'dashboard', icon: LayoutDashboard }] });
    const sales: Link[] = [];
    if (access?.customers) sales.push({ id: 'customers', icon: ContactRound });
    if (access?.costs) sales.push({ id: 'costs', icon: Calculator });
    if (access?.quotes) sales.push({ id: 'quotes', icon: FileText });
    if (access?.invoices) sales.push({ id: 'invoices', icon: ReceiptText });
    if (sales.length) groups.push({ name: 'Vertrieb', links: sales });
    const purchasing: Link[] = [];
    if (access?.suppliers) purchasing.push({ id: 'suppliers', icon: Truck });
    if (access?.purchases) purchasing.push({ id: 'purchases', icon: ShoppingCart });
    if (access?.stock) purchasing.push({ id: 'stock', icon: PackageSearch }, { id: 'warehouses', icon: Warehouse });
    if (purchasing.length) groups.push({ name: 'Einkauf', links: purchasing });
    const planning: Link[] = [];
    if (access?.staff) planning.push({ id: 'staff', icon: UsersRound });
    if (access?.ownTimes) planning.push({ id: 'ownTimes', icon: Clock3 });
    if (access?.payrollPeriods || access?.projectPeriods) planning.push({ id: 'periodInbox', icon: Inbox });
    if (access?.calendar) planning.push({ id: 'calendar', icon: CalendarDays });
    if (access?.board) planning.push({ id: 'board', icon: CalendarRange });
    if (access?.resources) planning.push({ id: 'resources', icon: Boxes });
    if (planning.length) groups.push({ name: 'Personal & Planung', planning: true, links: planning });
    const resources: Link[] = [];
    if (access?.projects || access?.orders) resources.push({ id: 'projects', icon: HardHat, label: 'Projekte & Aufträge' });
    if (access?.catalog) resources.push({ id: 'catalog', icon: Package });
    if (access?.documents) resources.push({ id: 'documents', icon: FolderOpen });
    if (access?.templates) resources.push({ id: 'templates', icon: Files });
    if (tenant.canManage) resources.push({ id: 'transfer', icon: ArrowLeftRight });
    if (resources.length) groups.push({ name: 'Betrieb', links: resources });
  }
  const admin: Link[] = [{ id: 'tenants', icon: Building2, label: 'Mandanten' }];
  if (tenant) admin.push({ id: 'organization', icon: Network });
  if (tenant?.canManage) admin.push({ id: 'wizard', icon: Settings2 });
  if (platform || session) admin.push({ id: 'security', icon: ShieldCheck });
  groups.push({ name: 'Verwaltung', links: admin });
  if (session) {
    const personal: Link[] = [{ id: 'portal', icon: ClipboardList }];
    if (tenant) personal.push({ id: 'privacy', icon: UserRoundCheck });
    groups.push({ name: 'Persönlich', links: personal });
  }
  return groups;
}

const desktopQuery = '(min-width: 64rem)';

function watchDesktop(listener: () => void) {
  const match = window.matchMedia(desktopQuery);
  match.addEventListener('change', listener);
  return () => match.removeEventListener('change', listener);
}

export function Shell(props: ShellProps) {
  const { current, user, busy, appearance, tenant, access, choices, children, select, open, logout } = props;
  const [collapsed, setCollapsed] = useState(false);
  const desktop = useSyncExternalStore(watchDesktop, () => window.matchMedia(desktopQuery).matches);
  const drawer = useRef<HTMLDialogElement>(null);
  const main = useRef<HTMLElement>(null);
  const groups = navigation(props);
  const planning = groups.some(group => group.planning && group.links.some(link => link.id === current));
  const canSearch = Boolean(tenant && access?.customers);
  const options = tenant && !choices.items.some(t => t.id === tenant.id) ? [tenant, ...choices.items] : choices.items;
  const target = tenant?.id;

  useLayoutEffect(() => {
    document.title = titles[current] + ' · CraftOS';
    main.current?.focus({ preventScroll: true });
    main.current?.scrollTo({ top: 0 });
    window.scrollTo({ top: 0 });
    return () => { document.title = 'CraftOS'; };
  }, [current, target]);

  useEffect(() => {
    function key(event: KeyboardEvent) {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k' && canSearch &&
          !event.altKey && !event.shiftKey && !event.repeat && !busy && !drawer.current?.open) {
        event.preventDefault();
        if (current === 'search') main.current?.querySelector<HTMLInputElement>('input[type=search]')?.focus();
        else open('search');
      }
    }
    window.addEventListener('keydown', key);
    return () => window.removeEventListener('keydown', key);
  }, [busy, canSearch, current, open]);

  useLayoutEffect(() => {
    if (desktop && drawer.current?.open) {
      drawer.current.close();
      main.current?.focus({ preventScroll: true });
    }
  }, [desktop]);

  function go(id: Destination) {
    drawer.current?.close();
    if (id !== current) open(id);
  }

  function contents(reduced: boolean, mobile = false) {
    return <>
      <div className="sidebar-heading">
        {!reduced && <Wordmark />}
        {mobile ? <button type="button" className="icon-action" aria-label="Menü schließen" onClick={() => drawer.current?.close()}>
          <X size={20} aria-hidden="true" />
        </button> : <button type="button" className="icon-action" onClick={() => setCollapsed(!collapsed)}
          aria-label={collapsed ? 'Navigation ausklappen' : 'Navigation einklappen'}
          title={collapsed ? 'Navigation ausklappen' : 'Navigation einklappen'}>
          {collapsed ? <PanelLeftOpen size={19} aria-hidden="true" /> : <PanelLeftClose size={19} aria-hidden="true" />}
        </button>}
      </div>
      <nav aria-label="Hauptnavigation">
        {groups.map(group => <div key={group.name ?? 'start'} className="nav-section">
          {group.name && !reduced && <p>{group.name}</p>}
          {group.links.map(({ id, icon: Icon, label }) => {
            const name = label ?? titles[id];
            return <button type="button" key={id} className="nav-item" title={reduced ? name : undefined}
              onClick={() => go(id)} disabled={busy} aria-current={current === id ? 'page' : undefined}>
              <Icon size={19} aria-hidden="true" />
              <span className={reduced ? 'sr-only' : undefined}>{name}</span>
            </button>;
          })}
        </div>)}
      </nav>
      <div className="sidebar-foot">
        <button type="button" className="nav-item" onClick={logout} disabled={busy} title={reduced ? 'Abmelden' : undefined}>
          <LogOut size={18} aria-hidden="true" /><span className={reduced ? 'sr-only' : undefined}>Abmelden</span>
        </button>
      </div>
    </>;
  }

  return <div className={'workspace' + (collapsed ? ' is-compact' : '')}>
    <a className="craft-skip" href="#inhalt">Zum Inhalt</a>
    {desktop && <aside className="workspace-sidebar">{contents(collapsed)}</aside>}
    <dialog aria-label="Navigation" ref={drawer} className="nav-drawer" closedby="any">
      {!desktop && <div className="drawer-body">{contents(false, true)}</div>}
    </dialog>
    <div className="workspace-body">
      <header className="workspace-header">
        <button type="button" aria-label="Menü öffnen" aria-haspopup="dialog" className="icon-action menu-trigger"
          onClick={() => drawer.current?.showModal()}><Menu size={21} aria-hidden="true" /></button>
        <div className="workspace-choice">
          <Building2 size={18} aria-hidden="true" />
          <select aria-label="Aktiver Mandant" disabled={busy} value={tenant?.id ?? ''}
            onChange={event => select(event.target.value)}>
            <option value="">{tenant ? 'Mandant wechseln' : 'Mandant wählen'}</option>
            {options.map(item => <option key={item.id} value={item.id}>
              {choiceName(options, item)}
            </option>)}
          </select>
          <ChevronDown size={16} aria-hidden="true" />
        </div>
        <div className="toolbar">
          {canSearch && <button type="button" className="quick-search" aria-label="Globale Suche Strg K" aria-keyshortcuts="Control+k Meta+k" title="Globale Suche (Strg+K)"
            disabled={busy} onClick={() => go('search')}>
            <Search size={18} aria-hidden="true" /><span>Globale Suche</span>{' '}<kbd>Strg K</kbd>
          </button>}
          <AppearanceSwitch {...appearance} busy={busy} />
          <button type="button" className="profile-link" title={user + ' · Mein Profil'} aria-label={'Mein Profil · ' + initials(user)}
            disabled={busy} onClick={() => go('profile')} aria-current={current === 'profile' ? 'page' : undefined}>
            <span className="avatar" aria-hidden="true">{initials(user) || <KeyRound size={17} aria-hidden="true" />}</span>
          </button>
        </div>
      </header>
      <main ref={main} data-planning={planning || undefined} id="inhalt" tabIndex={-1} className="workspace-main tenancy organization">
        {children}
      </main>
    </div>
  </div>;
}
