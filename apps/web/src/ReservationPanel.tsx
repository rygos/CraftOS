import { useLayoutEffect, useRef, useState } from 'react';
import { ArrowLeft, ClipboardList, Plus, RefreshCw } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { markings } from './material';
import type { ProjectIndex } from './projects';
import { RecordTable } from './RecordTable';
import { ReservationDetail } from './ReservationDetail';
import { NewReservation, PickForm } from './ReservationForms';
import { address, openReservations, previousSteps, readiness, reservationUrl, type HeldStock, type PickAction,
  type ReservationHistory, type Reservations, type Selection } from './reservations';
import { decimalText, type StockControls } from './stock';
import { evidenceTime } from './suppliers';
import { labelOf, type Place, type StockCard, type WarehouseAction } from './warehouses';

type Props = Pick<StockControls, 'api' | 'busy' | 'clear' | 'run'> & {
  company: string; path: string; card: StockCard; first: Reservations; places: Place[]; initialPlace: string;
  writable: boolean; post: boolean; save: WarehouseAction; refresh: (list: Reservations) => Promise<void>; back: () => void;
};

export function ReservationPanel({ company, path, card, first, places, initialPlace, writable, post, save, refresh, back,
  ...controls }: Props) {
  const { busy, api, clear, run } = controls;
  const { stock } = card.item;
  const [detail, setDetail] = useState<ReservationHistory>();
  const [orders, setOrders] = useState<ProjectIndex>();
  const [action, setAction] = useState<PickAction>();
  const [selection, select] = useState(openReservations);
  const [term, setTerm] = useState('');
  const summary = useRef<HTMLParagraphElement>(null);
  const focusSummary = useRef(false);
  useLayoutEffect(() => {
    if (focusSummary.current) summary.current?.focus();
    focusSummary.current = false;
  }, [first]);
  const amount = (quantity: string) => decimalText(quantity) + ' ' + stock.unit;
  const suggestions = [...new Set(first.items.map(row => row.order.number))];
  const available = card.journal.labels.some(row => !row.supplierId && row.free !== '0');
  const cancel = () => { clear(); setAction(undefined); setOrders(undefined); };
  const form = { card, path, places, save, cancel, busy };
  const read = (next: Selection, after?: string) => api<Reservations>(reservationUrl(path, next, after));

  function search(filter?: Selection, after?: string) {
    if (busy) return;
    void run(async () => {
      const next = filter ?? selection;
      const result = await read(next, after);
      const list = after ? { ...result, items: [...first.items, ...result.items] } : result;
      await refresh(list);
      focusSummary.current = !!filter || !!after;
      if (filter) {
        select(filter);
        setTerm(filter.order);
      }
    }, 'Reservierungen geladen.', 'Prüfen Sie die Auftragsnummer.');
  }

  async function show(row: HeldStock, saved = false) {
    const current = await api<ReservationHistory>(path + '/' + row.id);
    const next = { order: saved && orders ? '' : selection.order, closed: current.reservation.quantity === '0' };
    if (saved || detail || next.closed !== selection.closed || row.revision !== current.reservation.revision) {
      await refresh(await read(next));
      select(next);
      if (saved && orders) setTerm('');
    }
    setDetail(current);
    setOrders(undefined);
    setAction(undefined);
  }

  function earlier(page: ReservationHistory) {
    void run(async () => {
      const result = await api<ReservationHistory>(path + '/' + page.reservation.id + '?before=' + page.earlier);
      setDetail(previousSteps(page, result));
    }, 'Ältere Schritte geladen.');
  }

  function create() {
    void run(async () => setOrders(await api<ProjectIndex>('/projects/overview?orders=true&companyId=' + company)),
      'Reservierung vorbereitet.');
  }

  function content() {
    if (orders) return <NewReservation {...form} {...controls} company={company} orders={orders} initialPlace={initialPlace}
      done={row => show(row, true)} />;
    if (detail && action) return <PickForm {...form} row={detail.reservation} action={action} done={row => show(row, true)} />;
    if (detail) return <ReservationDetail detail={detail} places={places} stock={stock} busy={busy} post={post}
      writable={writable} back={() => { clear(); setDetail(undefined); }} earlier={() => earlier(detail)}
      choose={next => { clear(); setAction(next); }}
      refresh={() => void run(() => show(detail.reservation), 'Reservierung aktualisiert.')} />;

    const { closed, order } = selection;
    return <>
      <div className="record-tools">
        <ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Zum Lagerartikel</ActionButton>
        <ActionButton disabled={busy} onClick={() => search()}>
          <RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
      </div>
      <Panel titleId="reservation-index" title="Reservierungen" icon={ClipboardList} focusOnOpen
        caption={stock.article.name + ' · ' + stock.warehouse + ' · ' + labelOf(stock)}
        actions={writable && available && <button type="button" className="craft-action primary" aria-disabled={busy}
          onClick={busy ? undefined : create}><Plus size={16} aria-hidden="true" />Material reservieren</button>}>
        <dl className="stock-totals">
          <div><dt>Eigenbestand</dt><dd>{amount(stock.onHand)}</dd></div>
          <div><dt>Reserviert</dt><dd>{amount(stock.reserved)}</dd></div>
          <div><dt>Frei verfügbar</dt><dd>{amount(stock.available)}</dd></div>
        </dl>
        {(!writable || !available) && <p className="storage-note">{writable
          ? 'An diesem Lager ist kein freier Eigenbestand zum Reservieren vorhanden.' : 'Für dieses Lager haben Sie Lesezugriff.'}</p>}
        <div className="org-actions section-nav" role="group" aria-label="Status der Reservierungen">
          {[false, true].map(value => <ActionButton key={String(value)} aria-pressed={closed === value} disabled={busy}
            onClick={() => search({ closed: value, order: term.trim() })}>{value ? 'Abgeschlossen' : 'Offen'}</ActionButton>)}
        </div>
        <form className="material-filter" onSubmit={event => {
          event.preventDefault(); search({ order: term.trim(), closed });
        }}>
          <label>Auftragsnummer<input type="search" maxLength={80} readOnly={busy} value={term} list="reservation-orders"
            placeholder="Vollständige Nummer" onChange={event => { clear(); setTerm(event.currentTarget.value); }} /></label>
          <datalist id="reservation-orders">{suggestions.map(value => <option key={value} value={value} />)}</datalist>
          <button type="submit" className={writable && available ? 'craft-action' : 'craft-action primary'}
            aria-disabled={busy}>Suchen</button>
          <ActionButton disabled={busy} onClick={() => search({ closed, order: '' })}>Zurücksetzen</ActionButton>
        </form>
        <p className="crm-muted" role="status" ref={summary} tabIndex={-1}>
          {closed ? 'Abgeschlossen' : 'Offen'} · {first.items.length} {first.items.length === 1 ? 'Reservierung' : 'Reservierungen'}
          {' geladen'}{order && ' · Auftrag ' + order}
        </p>
        {first.items.length ? <div className="stock-list">
          <RecordTable entries={first.items} rowKey={row => row.id} caption="Reservierungen nach Auftrag und Platz" columns={[
            { label: 'Auftrag', render: row => <span className="stock-item"><strong>{row.order.number}</strong>
              <small>{row.reason}</small><small>{evidenceTime(row.createdAt)}</small></span> },
            { label: 'Lagerplatz', render: row => <span className="stock-item">{address(places, row.placeId)}
              {markings(row) && <small>{markings(row)}</small>}</span> },
            { label: 'Stand', render: row => <Tag tone={row.picked !== '0' && row.quantity === row.picked ? 'success' : 'neutral'}>
              {readiness(row)}</Tag> },
            { label: closed ? 'Ausgegeben' : 'Reserviert', numeric: true, render: row => <span className="stock-item">
              {amount(closed ? row.issued : row.quantity)}
              <small>{closed ? amount(row.released) + ' freigegeben' : amount(row.picked) + ' davon bereit'}</small></span> },
            { label: 'Details', render: row => <ActionButton disabled={busy}
              aria-label={'Öffnen · ' + row.order.number + ' · ' + address(places, row.placeId) + ' · ' + row.reason}
              onClick={() => void run(() => show(row), 'Reservierung geöffnet.')}>Öffnen</ActionButton> }
          ]} />
        </div> : <EmptyState>{order ? 'Für diese Auswahl gibt es keine Reservierungen.'
          : closed ? 'Noch keine abgeschlossenen Reservierungen.' : 'Für diesen Artikel gibt es keine offenen Reservierungen.'}</EmptyState>}
        {first.next && <ActionButton disabled={busy} onClick={() => search(undefined, first.next ?? undefined)}>
          Weitere Reservierungen laden</ActionButton>}
      </Panel>
    </>;
  }
  return <div className="workspace-stack stock-workspace">{content()}</div>;
}
