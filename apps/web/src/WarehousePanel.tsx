import { useState } from 'react';
import { ArrowLeft, ArrowUpRight, Boxes, Building2, CirclePlus, ClipboardList, HardHat, RefreshCw, Truck, Users, Warehouse } from 'lucide-react';
import { products, type Products } from './catalog';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { NewStock } from './StockEditors';
import { sources, stockPath, type Source, type StockAccess, type StockControls, type StockHistory } from './stock';
import { WarehouseAccess, WarehouseForm, PermitForm } from './WarehouseSetup';
import { ArticleCard, SafetyForm } from './WarehouseArticle';
import { prepareRefill, type RefillPlan } from './refills';
import { RefillForm } from './RefillForm';
import { MovementForm } from './MovementForm';
import { MaterialPanel, type MaterialView } from './MaterialPanel';
import type { Journal, Valuation } from './material';
import { CountPanel } from './CountPanel';
import type { CountPage } from './counts';
import { ReservationPanel } from './ReservationPanel';
import type { Reservations } from './reservations';
import { WarehouseStock } from './WarehouseStock';
import { branchName, findWarehouses, mergeWarehouse, warehousePath, warehouseTypes,
  type Permit, type Place, type Safety, type StockCard, type StoredArticle, type WarehouseAction,
  type WarehouseIndex, type WarehousePermission, type WarehouseStart, type WarehouseView } from './warehouses';
import './stock.css';
import './warehouses.css';

type Props = StockControls & { access: StockAccess; first?: WarehouseStart };
type Pane = { kind: 'overview' | 'register' | 'warehouse' | 'place' }
  | { kind: 'access'; people: WarehousePermission[] } | { kind: 'add'; catalog: Products }
  | { kind: 'permit'; place: Place; permits: Permit[] }
  | { kind: 'article'; card: StockCard } | { kind: 'post'; card: StockCard; options: Source[] }
  | { kind: 'refill'; plan: RefillPlan }
  | { kind: 'counts'; list: CountPage }
  | { kind: 'reservations'; card: StockCard; list: Reservations }
  | { kind: 'material'; card: StockCard; first: MaterialView }
  | { kind: 'safety'; card: StockCard; versions: Safety[] };
const symbols = { main: Warehouse, outside: Building2, vehicle: Truck, site: HardHat };

export function WarehousePanel({ first, access, ...controls }: Props) {
  const { busy, api, run, clear } = controls;
  const [company, setCompany] = useState(first?.company ?? '');
  const [index, setIndex] = useState(first?.index);
  const [view, setView] = useState(first?.view);
  const [pane, setPane] = useState<Pane>({ kind: first?.view ? 'warehouse' : 'overview' });
  const [query, setQuery] = useState('');
  const [placeId, selectPlace] = useState('');
  const [branch, setBranch] = useState('');
  const name = access.companies.find(c => c.id === company)?.name ?? '';
  const path = warehousePath(company);
  const itemPath = (row: StoredArticle) => stockPath(company) + '/' + row.stock.id;

  async function overview(next = company) {
    const updated = await api<WarehouseIndex>(warehousePath(next));
    if (company !== next) { setQuery(''); setBranch(''); }
    setIndex(updated);
    setCompany(next);
    setView(undefined);
    selectPlace('');
    setPane({ kind: 'overview' });
  }

  async function load(id: string) {
    setView(await api<WarehouseView>(path + '/' + id));
    setPane({ kind: 'warehouse' });
  }

  const save: WarehouseAction = (url, body, notice, invalid, done, conflict) => {
    void run(async () => {
      await done(await api(url, 'POST', body));
    }, notice, invalid, {
      activity: url.endsWith('/movements') ? 'Bestand wird gebucht …' : 'Lagerdaten werden gespeichert …',
      conflict: conflict ?? 'Der Stand hat sich geändert. Aktualisieren Sie das Lager und prüfen Sie die Angaben.',
      interrupted: 'Die Rückmeldung fehlt. Prüfen Sie den gespeicherten Stand vor dem nächsten Versuch.'
    });
  };

  function show(next: Pane) { clear(); setPane(next); }
  const picker = access.companies.length < 2 ? null : <label>Gesellschaft
    <select value={company} aria-disabled={busy} onChange={event => {
      const id = event.currentTarget.value;
      if (!busy && id) void run(() => overview(id), 'Lager geladen.');
    }}>
      {!company && <option value="">Gesellschaft wählen…</option>}
      {access.companies.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
    </select></label>;

  if (!index) return <Panel titleId="storage-select" title="Gesellschaft wählen" icon={Building2} focusOnOpen>
    {picker ?? <EmptyState>Für die Lagerübersicht benötigen Sie die Zuordnung zu einer Gesellschaft.</EmptyState>}
  </Panel>;
  const { rights, warehouses, branches } = index;
  const form = { busy, save, clear };
  if (pane.kind === 'register') return <WarehouseForm {...form} index={index} path={path} company={name}
    cancel={() => show({ kind: 'overview' })} done={async result => {
      setIndex(await api<WarehouseIndex>(path));
      setQuery(''); setBranch('');
      await load(result.id);
    }} />;

  if (view && pane.kind !== 'overview') {
    const { warehouse, places } = view;
    const url = path + '/' + warehouse.id;
    const cancel = () => show({ kind: 'warehouse' });
    const reload = () => load(warehouse.id);

    async function readCard(item: StoredArticle, list?: Reservations, trace = false) {
      const [history, journal] = await Promise.all([api<StockHistory>(itemPath(item)), api<Journal>(itemPath(item) + '/journal')]);
      if (history.balance.sequence !== item.stock.sequence ||
        journal.destinations.some(d => d.accountId === item.stock.id && d.sequence !== item.stock.sequence)) throw 409;
      const card = { item, history, journal };
      if (list && !journal.rights.reserve) throw 403;
      if (trace) setPane({ kind: 'material', card, first: { section: 'journal' } });
      else setPane(list ? { kind: 'reservations', card, list } : { kind: 'article', card });
    }

    async function refreshedItem(id: string) {
      let result = await api<WarehouseView>(url);
      while (!result.items.some(row => row.stock.id === id) && result.next) {
        result = mergeWarehouse(result, await api<WarehouseView>(url + '?after=' + result.next));
      }
      setView(result);
      const item = result.items.find(row => row.stock.id === id);
      if (!item) throw 404;
      return item;
    }

    async function refreshCard(id: string, list?: Reservations, trace = false) {
      await readCard(await refreshedItem(id), list, trace);
    }

    if (pane.kind === 'refill') return <RefillForm {...form} plan={pane.plan} name={warehouse.name} initialPlace={placeId}
      path={stockPath(company) + '/' + pane.plan.source.accountId + '/movements'} cancel={cancel}
      done={async () => {
        await refreshedItem(pane.plan.stock.id);
        selectPlace('');
        setPane({ kind: 'warehouse' });
      }} />;
    if (pane.kind === 'counts') return <CountPanel {...form} run={run} api={api} first={pane.list} view={view}
      path={url + '/counts'} initialPlace={placeId} back={() => void run(reload, 'Lager geladen.')}
      journal={id => void run(() => refreshCard(id, undefined, true), 'Bewegungsjournal geladen.')} />;
    if (pane.kind === 'add') return <NewStock {...controls} name={name + ' · ' + warehouse.name} company={company}
      filter={warehouse.code} codes={[warehouse.code]} locations={[warehouse.code]} catalog={pane.catalog}
      saved={id => refreshCard(id)} cancel={cancel} />;
    if (pane.kind === 'place') return <WarehouseForm {...form} index={index} path={url + '/places'} company={name}
      existing={view} done={reload} cancel={cancel} />;
    if (pane.kind === 'access') return <WarehouseAccess {...form} path={url + '/access'} caption={branchName(warehouse)}
      people={pane.people} cancel={cancel} done={reload} />;
    if (pane.kind === 'permit') return <PermitForm {...form} path={url + '/places/' + pane.place.id + '/permits'}
      place={pane.place} permits={pane.permits} canRelease={rights.permit && warehouse.writable} cancel={cancel} done={reload} />;

    if ('card' in pane) {
      const card = pane.card;
      const item = card.item;
      const id = item.stock.id;
      const base = itemPath(item);
      const back = () => show({ kind: 'article', card });
      const done = () => refreshCard(id);
      const canWrite = warehouse.writable && card.history.writable;
      if (pane.kind === 'reservations') return <ReservationPanel {...form} api={api} run={run} card={card}
        path={base + '/reservations'} company={company} places={places} initialPlace={placeId} first={pane.list}
        writable={canWrite} post={access.post} back={back} refresh={list => refreshCard(id, list)} />;
      if (pane.kind === 'material') return <MaterialPanel {...form} api={api} run={run} card={card} post={access.post}
        first={pane.first} company={company} back={back} done={done} />;
      if (pane.kind === 'post') return <MovementForm {...form} initialPlace={placeId} path={base + '/movements'}
        api={api} run={run} card={card} company={company}
        places={places} options={pane.options} consign={rights.consign} done={done} cancel={back} />;
      if (pane.kind === 'safety') return <SafetyForm {...form} path={base + '/safety'} item={item} versions={pane.versions}
        edit={canWrite && rights.mark} decide={canWrite && rights.approve} done={done} cancel={back} />;
      return <ArticleCard card={card} busy={busy} places={places} back={cancel}
        refresh={() => void run(done, 'Lagerartikel geladen.')}
        trace={() => show({ kind: 'material', card, first: { section: 'journal' } })}
        reservations={card.journal.rights.reserve ? () => void run(async () => {
          const list = await api<Reservations>(base + '/reservations');
          await refreshCard(id, list);
        }, 'Reservierungen geladen.') : undefined}
        tracking={card.journal.canChangeTracking ? () => show({ kind: 'material', card, first: { section: 'tracking' } }) : undefined}
        valuation={card.journal.rights.value ? () => void run(async () => {
          const value = await api<Valuation>(base + '/valuation');
          setPane({ kind: 'material', card, first: { section: 'value', value } });
        }, 'Lagerwert geladen.') : undefined}
        post={canWrite && access.post ? () => void run(async () => {
          const options = rights.consign ? await sources(api, item.stock.article) : [];
          setPane({ kind: 'post', card, options });
        }, 'Buchung vorbereitet.') : undefined}
        safety={item.hazard || (rights.mark && canWrite) ? () => void run(async () => {
          setPane({ kind: 'safety', card, versions: await api<Safety[]>(base + '/safety') });
        }, 'Sicherheitsinformationen geladen.') : undefined}
        earlier={before => void run(async () => {
          const more = await api<StockHistory>(base + '?before=' + before);
          if (more.balance.sequence !== item.stock.sequence) throw 409;
          setPane({ kind: 'article', card: { ...card, history: { ...more, movements: [...card.history.movements, ...more.movements] } } });
        }, 'Weitere Bewegungen geladen.')} />;
    }

    return <div className="workspace-stack stock-workspace">
      <div className="record-tools">
        <ActionButton disabled={busy} onClick={() => void run(() => overview(), 'Lager geladen.')}>
          <ArrowLeft size={16} aria-hidden="true" />Zur Lagerübersicht</ActionButton>
        <div className="org-actions">
          {rights.counts && <ActionButton disabled={busy} onClick={() => void run(async () => {
            const [current, list] = await Promise.all([api<WarehouseView>(url), api<CountPage>(url + '/counts')]);
            setView(current);
            setPane({ kind: 'counts', list });
          }, 'Inventur geladen.')}><ClipboardList size={16} aria-hidden="true" />Inventur</ActionButton>}
          {rights.manage && <ActionButton disabled={busy} onClick={() => void run(async () => {
            setPane({ kind: 'access', people: await api<WarehousePermission[]>(url + '/access') });
          }, 'Zugriffe geladen.')}><Users size={16} aria-hidden="true" />Lagerzugriff</ActionButton>}
          <ActionButton disabled={busy} onClick={() => void run(reload, 'Lager geladen.')}>
            <RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
        </div>
      </div>
      <WarehouseStock view={view} placeId={placeId} select={selectPlace} busy={busy} manage={rights.manage}
        addPlace={() => show({ kind: 'place' })}
        addArticle={warehouse.writable && access.levels ? () => void run(async () => {
          setPane({ kind: 'add', catalog: await api<Products>(products + '/search', 'POST', {}) });
        }, 'Artikelstamm geladen.') : undefined}
        permit={place => void run(async () => {
          setPane({ kind: 'permit', place, permits: await api<Permit[]>(url + '/places/' + place.id + '/permits') });
        }, 'Platzfreigaben geladen.')}
        open={item => void run(() => readCard(item), 'Lagerartikel geladen.')}
        refill={item => void run(async () => {
          const source = item.refill?.source;
          if (!source) throw 409;
          const journal = await api<Journal>(stockPath(company) + '/' + source.accountId + '/journal');
          setPane({ kind: 'refill', plan: prepareRefill(item, journal) });
        }, 'Umlagerung vorbereitet.', undefined, {
          activity: 'Freie Bestände werden geprüft …',
          conflict: 'Der Bestand hat sich geändert. Aktualisieren Sie das Lager und prüfen Sie den neuen Vorschlag.',
          interrupted: 'Die Lagerplätze konnten nicht geladen werden. Versuchen Sie es erneut.'
        })}
        more={() => void run(async () => {
          if (view.next) setView(mergeWarehouse(view, await api<WarehouseView>(url + '?after=' + view.next)));
        }, 'Weitere Artikel geladen.')} />
    </div>;
  }

  const filtered = findWarehouses(warehouses, query, branch);
  const locations = new Map(warehouses.map(w => [w.branch.id, w.branch]));
  const canRegister = rights.manage && branches.length > 0;
  return <div className="workspace-stack stock-workspace">
    <Panel titleId="storage-index" title="Lager und Standorte" caption={name} icon={Warehouse} focusOnOpen
      actions={<><ActionButton disabled={busy} onClick={() => void run(() => overview(), 'Lager geladen.')}>
        <RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
        {canRegister && <button className="craft-action primary" aria-disabled={busy}
          onClick={busy ? undefined : () => show({ kind: 'register' })}>
          <CirclePlus size={16} aria-hidden="true" />Lager anlegen</button>}</>}>
      {(warehouses.length > 0 || picker) && <div className="storage-filters">
        {picker}
        {warehouses.length > 0 && <>
          <label>Niederlassung<select value={branch} disabled={busy} onChange={event => { clear(); setBranch(event.currentTarget.value); }}>
            <option value="">Alle Niederlassungen</option>
            {[...locations.values()].map(b => <option key={b.id} value={b.id}>{branchName(b)}</option>)}
          </select></label>
          <label>Lager suchen<input type="search" value={query} readOnly={busy} list="warehouse-search" autoComplete="off"
            placeholder="Name, Kürzel, Fahrzeug oder Baustelle" onChange={event => { clear(); setQuery(event.currentTarget.value); }} /></label>
          <datalist id="warehouse-search">{warehouses.map(w => <option key={w.id} value={w.code}>{w.name}</option>)}</datalist>
          {(query || branch) && <ActionButton disabled={busy} onClick={() => { setBranch(''); setQuery(''); clear(); }}>Zurücksetzen</ActionButton>}
        </>}
      </div>}
      {index.unassigned.length > 0 && <p className="storage-note">
        Noch ohne Niederlassung · {index.unassigned.join(', ')}. Wählen Sie beim Anlegen das vorhandene Kürzel.
      </p>}
      {filtered.length ? <>
        <dl className="stock-totals" aria-label="Gefilterte Lager">
          <div><dt>Lager im Filter</dt><dd>{filtered.length}</dd></div>
          <div><dt>Lagerorte</dt><dd>{filtered.reduce((sum, w) => sum + w.locations, 0)}</dd></div>
          <div><dt>Lagerplätze</dt><dd>{filtered.reduce((sum, w) => sum + w.places, 0)}</dd></div>
          <div><dt>Artikelpositionen</dt><dd>{filtered.reduce((sum, w) => sum + w.accounts, 0)}</dd></div>
        </dl>
        <RecordTable entries={filtered} rowKey={w => w.id} caption="Lager nach Niederlassung" columns={[
          { label: 'Lager', size: 'wide', render: w => {
            const Icon = symbols[w.kind];
            return <button className="record-link" aria-disabled={busy} onClick={busy ? undefined : () =>
              void run(() => load(w.id), 'Lager geladen.')}>
              <Icon size={18} aria-hidden="true" /><span className="stock-item">{w.name}<small>{w.code}</small></span>
              <ArrowUpRight size={16} aria-hidden="true" /></button>;
          } },
          { label: 'Typ und Zuordnung', render: w => <span className="stock-item">{warehouseTypes[w.kind]}
            {w.assignment && <small>{w.assignment}</small>}</span> },
          { label: 'Niederlassung', render: w => branchName(w.branch) },
          { label: 'Plätze', numeric: true, size: 'short', render: w => w.places },
          { label: 'Artikel', numeric: true, size: 'short', render: w => w.accounts },
          { label: 'Zugriff', render: w => <Tag tone={w.writable ? 'success' : 'neutral'}>
            {w.writable ? 'Zugeordnet' : 'Nur lesen'}</Tag> }
        ]} />
      </> : <EmptyState icon={Boxes}>{warehouses.length ? 'Kein Lager entspricht der Auswahl.'
        : !rights.manage ? 'Für diese Gesellschaft wurde Ihnen noch kein Lager zugeordnet.'
          : branches.length ? 'Legen Sie das erste Lager mit einem Ort und einem Platz an.'
            : 'Legen Sie unter „Unternehmensstruktur“ zuerst eine Niederlassung an.'}</EmptyState>}
    </Panel>
  </div>;
}
