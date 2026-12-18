import { useLayoutEffect, useRef } from 'react';
import { ArrowLeft, ArrowUpRight, RefreshCw, Truck } from 'lucide-react';
import { ActionButton, EmptyState, Panel, Tag } from './design';
import { datesPath, filters, quantity, type DeliveryFilter, type Due, type DuePage } from './goods';
import type { Office } from './purchases';
import { RecordTable } from './RecordTable';
import { date } from './sales';

export type DeliveryList = { kind: 'deliveries'; page: DuePage; filter: DeliveryFilter };
type Props = Office & DeliveryList & {
  back: () => void; update: (next: DeliveryList) => void; show: (row: Due) => void;
};

export function Deliveries({ busy, api, company, name, run, page, filter, update, back, show }: Props) {
  const count = useRef<HTMLParagraphElement>(null);
  const focus = useRef(false);
  useLayoutEffect(() => {
    if (focus.current) count.current?.focus();
    focus.current = false;
  }, [page]);

  function load(next: DeliveryFilter, more = false) {
    if (busy) return;
    void run(async () => {
      const result = await api<DuePage>(datesPath(company, next, more ? page : undefined));
      if (more) {
        const ids = new Set(result.items.map(row => row.demandId));
        result.items = [...page.items.filter(row => !ids.has(row.demandId)), ...result.items];
      }
      focus.current = more;
      update({ kind: 'deliveries', filter: next, page: result });
    }, 'Liefertermine geladen.');
  }

  return <div className="purchasing deliveries">
    <Panel titleId="goods-list" title="Wareneingang" icon={Truck} focusOnOpen
      caption={name + ' · Stand ' + date(page.today)}
      actions={<>
        <ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Arbeitsliste</ActionButton>
        <ActionButton disabled={busy} onClick={() => load(filter)}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
      </>}>
      <div className="record-tools">
        <div className="org-actions section-nav" role="group" aria-label="Lieferumfang">
          {(['open', 'late', 'complete'] as const).map(key =>
            <ActionButton key={key} aria-pressed={key === filter} disabled={busy} onClick={() => load(key)}>
              {filters[key]}</ActionButton>)}
        </div>
        <p className="crm-muted" role="status" tabIndex={-1} ref={count}>
          {page.items.length === 1 ? '1 Position geladen' : page.items.length + ' Positionen geladen'}</p>
      </div>
      {page.items.length ? <RecordTable entries={page.items} rowKey={row => row.demandId}
        caption={'Liefertermine · ' + filters[filter]} columns={[
          { label: 'Bestellposition', render: row => <span className="purchase-line">
            <button type="button" className="record-link" aria-disabled={busy} onClick={busy ? undefined : () => show(row)}
              aria-label={row.article + ' · ' + row.destination + ' · ' + row.number + ' · Pos. ' + row.position}>
              {row.article}<ArrowUpRight size={16} aria-hidden="true" /></button>
            <small>{row.number} · Pos. {row.position}{row.variant && ' · ' + row.variant}</small></span> },
          { label: 'Lieferung', render: row => <span className="purchase-line">{row.supplier}
            <small>{row.site ? 'Baustelle ' : 'Lager '}{row.destination}</small></span> },
          { label: 'Liefertermin', render: row => <span className="purchase-line">
            <strong>{date(row.expectedOn)}</strong>
            {row.neededBy !== row.expectedOn && <small>Bedarf {date(row.neededBy)}</small>}</span> },
          { label: 'Stand', render: row => filter === 'complete' ? <Tag tone="success">Geliefert</Tag>
            : row.late ? <Tag tone="danger">Überfällig</Tag> : row.expectedOn === page.today
              ? <Tag tone="warning">Heute fällig</Tag> : <Tag>Ausstehend</Tag> },
          { label: 'Noch offen', numeric: true, render: row => <span className="purchase-line purchase-amount">
            <strong>{quantity(row.remaining, row.unit)}</strong><small>von {quantity(row.ordered, row.unit)}</small></span> }
        ]} /> : <EmptyState>{filter === 'complete' ? 'Noch keine vollständig gelieferten Positionen.'
          : filter === 'late' ? 'Keine überfälligen Lieferungen.' : 'Keine ausstehenden Lieferungen.'}</EmptyState>}
      {page.next && <ActionButton disabled={busy} onClick={() => load(filter, true)}>Weitere Positionen laden</ActionButton>}
    </Panel>
  </div>;
}
