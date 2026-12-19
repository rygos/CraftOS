import { useState } from 'react';
import { ArrowUpRight, Boxes, CirclePlus, ClipboardList, Landmark, RefreshCw, Scale, ShoppingBasket, ShoppingCart, Truck } from 'lucide-react';
import { extended, type Page } from './catalog';
import type { StockControls } from './stock';
import { Deliveries, type DeliveryList } from './Deliveries';
import { DeliveryDetail } from './DeliveryDetail';
import { datesPath, deliveryPath, type Delivery, type DeliveryFilter, type DuePage } from './goods';
import { ActionButton, EmptyState, Panel } from './design';
import { RecordTable } from './RecordTable';
import { date, field } from './sales';
import { decimal } from './prices';
import { suppliersPath, type SupplierIndex } from './suppliers';
import { DemandEditor } from './DemandEditor';
import { InquiryPanel } from './InquiryPanel';
import { inquiryPath, type InquiryOptions } from './inquiries';
import { IdsPanel } from './IdsPanel';
import { PurchaseDetail } from './PurchaseDetail';
import { DemandArticle, DemandOrigin, PurchaseStatusTag, StartEditor } from './PurchaseLines';
import { euros, purchasesPath, types, units, type Board, type Demand, type Intake, type Office, type Order,
  type Project, type PurchaseAccess, type Receipt } from './purchases';
import './purchases.css';

type Props = StockControls & { access: PurchaseAccess; first?: Board };
type View = { kind: 'board' } | { kind: 'intake'; data: Intake } | { kind: 'limit' } | { kind: 'ids'; suppliers: SupplierIndex }
  | { kind: 'inquiry'; first?: InquiryOptions }
  | { kind: 'prepare'; selected: Demand[] } | { kind: 'order'; order: Order }
  | DeliveryList | { kind: 'delivery'; file: Delivery; from: 'order' | DeliveryFilter }
  | { kind: 'saved'; orderId?: string | null };

export function PurchasesPanel({ access, first, ...controls }: Props) {
  const { busy, api, clear, run } = controls;
  const [office, setOffice] = useState(first ? access.companies[0].id : '');
  const [board, setBoard] = useState(first);
  const [view, setView] = useState<View>({ kind: 'board' });
  const [selected, setSelected] = useState<Demand[]>([]);
  const companies = board?.access.companies ?? access.companies;
  const name = companies.find(c => c.id === office)?.name ?? '';
  const scoped = { ...controls, company: office, name };
  const path = purchasesPath(office);

  async function load(company: string) {
    const next = await api<Board>(purchasesPath(company) + '/board');
    setBoard(next);
    setOffice(company);
    setSelected([]);
    setView({ kind: 'board' });
  }

  function reload() {
    void run(() => load(office), 'Arbeitsliste geladen.');
  }

  function local(next: View) {
    clear();
    setView(next);
  }

  function intake() {
    void run(async () => {
      const suppliers = await api<SupplierIndex>(suppliersPath);
      const projects = board?.access.rights.projects ? await api<Page<Project>>(path + '/projects') : undefined;
      setView({ kind: 'intake', data: { suppliers, projects } });
    }, 'Bedarfserfassung geladen.');
  }

  function ids() {
    void run(async () => {
      const suppliers = await api<SupplierIndex>(suppliersPath);
      setView({ kind: 'ids', suppliers });
    }, 'Lieferanten geladen.');
  }

  async function read(id: string) {
    const order = await api<Order>(path + '/orders/' + id);
    setView({ kind: 'order', order });
  }

  function open(id: string) {
    void run(() => read(id), 'Bestellung geladen.');
  }

  function monitor(filter: DeliveryFilter = 'open') {
    void run(async () => {
      const page = await api<DuePage>(datesPath(office, filter));
      setView({ kind: 'deliveries', page, filter });
    }, 'Liefertermine geladen.');
  }

  function showDelivery(id: string, demandId: string, from: 'order' | DeliveryFilter) {
    void run(async () => {
      const file = await api<Delivery>(deliveryPath(office, id, demandId));
      setView({ kind: 'delivery', file, from });
    }, 'Wareneingang geladen.');
  }

  function receive(receipt: Receipt) {
    setView({ kind: 'saved', orderId: receipt.orderId });
    return receipt.orderId ? read(receipt.orderId) : load(office);
  }

  if (view.kind === 'saved') {
    const id = view.orderId;
    return <Panel title="Änderung gespeichert" titleId="purchase-saved" focusOnOpen>
      <p>{busy ? 'Der aktuelle Stand wird abgerufen.' : 'Die Änderung ist bestätigt. Rufen Sie den aktuellen Stand erneut ab.'}</p>
      <ActionButton disabled={busy} onClick={id ? () => open(id) : reload}>
        {id ? 'Bestellung öffnen' : 'Arbeitsliste laden'}</ActionButton>
    </Panel>;
  }
  if (view.kind === 'deliveries') return <Deliveries {...scoped} {...view} update={setView}
    back={reload} show={row => showDelivery(row.orderId, row.demandId, view.filter)} />;
  if (view.kind === 'delivery') {
    const { file, from } = view;
    return <DeliveryDetail {...scoped} shipment={file} fromOrder={from === 'order'}
      order={() => open(file.orderId)} update={next => setView({ ...view, file: next })}
      refresh={() => showDelivery(file.orderId, file.demand.id, from)}
      back={() => from === 'order' ? open(file.orderId) : monitor(from)} />;
  }
  if (view.kind === 'order') return <PurchaseDetail key={view.order.id + ':' + view.order.events[0].sequence} {...scoped} order={view.order} back={reload}
    delivery={id => showDelivery(view.order.id, id, 'order')}
    refresh={() => open(view.order.id)} replace={order => setView({ kind: 'order', order })} />;

  const picker = companies.length < 2 ? null : <label>Gesellschaft
    <select value={office} disabled={busy || selected.length > 0} onChange={event => {
      const id = event.currentTarget.value;
      if (id) void run(() => load(id), 'Arbeitsliste geladen.');
    }}>
      {!office && <option value="">Gesellschaft wählen…</option>}
      {companies.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
    </select></label>;

  if (!board) return <Panel titleId="purchase-select" title="Einkauf öffnen" icon={Landmark} focusOnOpen>
    {picker ?? <EmptyState>Für den Einkauf benötigen Sie die Zuordnung zu einer Gesellschaft.</EmptyState>}
  </Panel>;

  const rights = board.access.rights;
  const cancel = () => local({ kind: 'board' });
  if (view.kind === 'inquiry') return <InquiryPanel {...scoped} demands={board.open.items} first={view.first} back={cancel} />;
  if (view.kind === 'intake') return <DemandEditor {...scoped} data={view.data} board={board} cancel={cancel} receive={receive} />;
  if (view.kind === 'ids') return <IdsPanel {...scoped} first={view.suppliers} today={board.access.today}
    back={cancel} local={rights.testEnabled && rights.testSupplier} saved={() => {
      setView({ kind: 'saved' });
      return load(office);
    }} />;
  if (view.kind === 'limit') return <LimitEditor {...scoped} board={board} cancel={cancel} saved={() => {
    setView({ kind: 'saved' });
    return load(office);
  }} />;
  if (view.kind === 'prepare') return <StartEditor {...scoped} demands={view.selected} today={board.access.today}
    cancel={cancel} open={order => { setSelected([]); setView({ kind: 'order', order }); }} />;

  const supplier = selected[0];
  const inquiry = rights.inquiries && selected.length <= 1 && <ActionButton data-action="inquiry" disabled={busy} onClick={() => {
    if (!supplier) return local({ kind: 'inquiry' });
    void run(async () => {
      const first = await api<InquiryOptions>(inquiryPath(office) + '/options', 'POST', { demandId: supplier.id });
      setView({ kind: 'inquiry', first });
    }, 'Lieferantenauswahl geladen.');
  }}><Scale size={17} aria-hidden="true" />Preisabfrage</ActionButton>;
  const nextDemand = board.open.next;
  const nextOrder = board.orders.next;
  function toggle(row: Demand) {
    setSelected(items => items.some(item => item.id === row.id)
      ? items.filter(item => item.id !== row.id) : [...items, row]);
    clear();
  }
  return <div className="workspace-stack purchasing">
    <div className="record-tools purchase-toolbar">
      {picker ?? <strong>{name}</strong>}
      <div className="panel-actions">
        <span className="crm-muted">Freigabegrenze · {board.limit ? euros(board.limit.amount) : 'nicht festgelegt'}</span>
        {rights.receipts && <ActionButton disabled={busy || !!supplier} onClick={() => monitor()}>
          <Truck aria-hidden="true" size={17} />Wareneingang</ActionButton>}
        {rights.manageLimit && <ActionButton disabled={busy || !!supplier} onClick={() => local({ kind: 'limit' })}>
          Grenze {board.limit ? 'ändern' : 'festlegen'}</ActionButton>}
        <ActionButton disabled={busy || !!supplier} onClick={reload}><RefreshCw aria-hidden="true" size={16} />Aktualisieren</ActionButton>
      </div>
    </div>
    <div className="purchase-lists">
      <Panel titleId="purchase-demands" title="Offene Bedarfe" icon={Boxes} focusOnOpen
        caption={rights.edit && board.open.items.length ? 'Für eine Sammelbestellung mehrere Positionen eines Lieferanten auswählen.' : undefined}
        actions={rights.edit && !supplier && <>
          {inquiry}
          <ActionButton disabled={busy} onClick={ids}><ShoppingBasket size={17} aria-hidden="true" />IDS-Warenkorb</ActionButton>
          <button className="craft-action primary" aria-disabled={busy} onClick={busy ? undefined : intake}>
            <CirclePlus aria-hidden="true" size={17} />Bedarf erfassen</button></>}>
        {!board.open.items.length ? <EmptyState icon={Boxes}>Es gibt keine offenen Bedarfe für diese Gesellschaft.</EmptyState>
          : <RecordTable caption="Bedarfe nach Erfassung" entries={board.open.items} rowKey={d => d.id} columns={[
            { label: 'Artikel', render: row => {
              const selectedNow = selected.some(s => s.id === row.id);
              const other = supplier && supplier.supplierId !== row.supplierId;
              return rights.edit ? <label className="quote-check purchase-choice">
                <input type="checkbox" checked={selectedNow} onChange={() => toggle(row)}
                  disabled={busy || other || !selectedNow && selected.length >= 100}
                  aria-label={row.article.name + ' · ' + row.supplier + ' · ' + units(row) + ' · ' + date(row.neededBy)} />
                <DemandArticle row={row} /></label> : <DemandArticle row={row} />;
            } },
            { label: 'Lieferant', render: row => row.supplier },
            { label: 'Für', render: row => <span className="purchase-line">
              <DemandOrigin row={row} /><small>bis {date(row.neededBy)}</small></span> },
            { label: 'Menge', numeric: true, render: row => <span className="purchase-line purchase-amount">
              {units(row)}<small>je {euros(row.unitNet)} netto</small></span> }
          ]} />}
        {nextDemand && <ActionButton disabled={busy} onClick={() => void run(async () => {
          const more = await api<Board['open']>(path + '/demands?after=' + nextDemand);
          setBoard({ ...board, open: extended(board.open, more) });
        }, 'Weitere Bedarfe geladen.')}>Weitere Bedarfe laden</ActionButton>}
        {supplier && <div className="record-tools purchase-selection">
          <strong role="status">{selected.length} ausgewählt · {supplier.supplier}</strong>
          <div className="panel-actions">
            {inquiry}
            <ActionButton disabled={busy} onClick={() => setSelected([])}>Auswahl aufheben</ActionButton>
            <button type="button" className="craft-action primary" aria-disabled={busy}
              onClick={busy ? undefined : () => local({ kind: 'prepare', selected })}>
              <ShoppingCart size={17} aria-hidden="true" />Bestellung vorbereiten</button>
          </div>
        </div>}
      </Panel>
      <Panel titleId="purchase-register" title="Bestellverlauf" icon={ClipboardList}>
        {!board.orders.items.length ? <EmptyState icon={ShoppingCart}>Die erste Bestellung erscheint hier als Entwurf.</EmptyState>
          : <RecordTable caption="Bestellverlauf" entries={board.orders.items} rowKey={o => o.id} columns={[
            { label: 'Bestellung', render: o => <span className="purchase-line">
              <button className="record-link" aria-disabled={busy || !!supplier}
                onClick={busy || supplier ? undefined : () => open(o.id)}>{o.number}<ArrowUpRight size={16} aria-hidden="true" /></button>
              <small>{date(o.orderDate)}</small></span> },
            { label: 'Lieferant', render: o => <span className="purchase-line">{o.supplier}<small>{types[o.kind]}</small></span> },
            { label: 'Status', render: o => <PurchaseStatusTag state={o.status} /> },
            { label: 'Netto', numeric: true, render: o => <strong>{euros(o.net)}</strong> }
          ]} />}
        {nextOrder && <ActionButton disabled={busy} onClick={() => void run(async () => {
          const more = await api<Board['orders']>(path + '/orders?after=' + nextOrder);
          setBoard({ ...board, orders: extended(board.orders, more) });
        }, 'Weitere Bestellungen geladen.')}>Weitere Bestellungen laden</ActionButton>}
      </Panel>
    </div>
  </div>;
}

function LimitEditor({ board, cancel, busy, api, run, name, company, saved }: Office & {
  board: Board; cancel: () => void; saved: () => Promise<void>;
}) {
  const limit = board.limit;
  return <div className="purchasing"><Panel titleId="purchase-limit" title="Freigabegrenze" icon={Landmark} caption={name} focusOnOpen>
    <p className="purchase-copy">Die Grenze gilt je Bestellung. Höhere Beträge erfordern eine unbeschränkte Freigabe.</p>
    {limit && <p>Aktuell <strong>{euros(limit.amount)} netto</strong> · {limit.reason}</p>}
    <form className="purchase-form" onSubmit={event => {
      event.preventDefault();
      if (busy) return;
      const data = new FormData(event.currentTarget);
      void run(async () => {
        await api(purchasesPath(company) + '/limit', 'POST', { revision: limit?.revision ?? 0,
          amount: decimal(field(data, 'amount')), reason: field(data, 'reason') });
        await saved();
      }, 'Freigabegrenze gespeichert.', 'Geben Sie einen geänderten Betrag über null und einen Grund ein.');
    }}>
      <div className="crm-fields">
        <label>Grenze netto in EUR<input name="amount" readOnly={busy} required inputMode="decimal" maxLength={15}
          pattern="[0-9]{1,12}([,.][0-9]{1,2})?" defaultValue={limit?.amount.replace('.', ',')} /></label>
        <label>Begründung<input name="reason" readOnly={busy} maxLength={300} required /></label>
      </div>
      <div className="org-actions"><button className="craft-action primary" aria-disabled={busy}>Grenze speichern</button>
        <ActionButton disabled={busy} onClick={cancel}>Abbrechen</ActionButton></div>
    </form>
  </Panel></div>;
}
