import { useLayoutEffect, useRef } from 'react';
import { ArrowLeft, ClipboardCheck, History, RefreshCw } from 'lucide-react';
import { ActionButton, Panel, Tag } from './design';
import { markings } from './material';
import { RecordTable } from './RecordTable';
import { address, readiness, remaining, stepNames, type PickAction, type ReservationHistory } from './reservations';
import { decimalText } from './stock';
import { evidenceTime } from './suppliers';
import type { ArticleStock, Place } from './warehouses';

type Props = {
  detail: ReservationHistory; stock: ArticleStock; places: Place[]; writable: boolean; post: boolean; busy: boolean;
  back: () => void; refresh: () => void; earlier: () => void; choose: (action: PickAction) => void;
};

export function ReservationDetail({ detail, stock, places, writable, post, busy, back, refresh, earlier, choose }: Props) {
  const { reservation: row, steps } = detail;
  const previous = useRef(detail);
  const marker = useRef<HTMLParagraphElement>(null);
  useLayoutEffect(() => {
    if (previous.current !== detail) marker.current?.focus();
    previous.current = detail;
  }, [detail]);
  const amount = (quantity: string) => decimalText(quantity) + ' ' + stock.unit;
  const open = remaining(row);
  const active = row.quantity !== '0';
  return <>
    <div className="record-tools">
      <ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Zur Reservierungsliste</ActionButton>
      <ActionButton disabled={busy} onClick={refresh}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
    </div>
    <Panel titleId="reservation-detail" title={'Auftrag ' + row.order.number} icon={ClipboardCheck} focusOnOpen
      caption={stock.article.name + ' · ' + stock.warehouse + ' · ' + address(places, row.placeId)}>
      <div className="record-tools">
        <Tag tone={active && open === '0' ? 'success' : 'neutral'}>{readiness(row)}</Tag>
        {markings(row) && <strong>{markings(row)}</strong>}
      </div>
      <dl className="stock-totals">
        <div><dt>Ursprünglich</dt><dd>{amount(row.initial)}</dd></div>
        <div><dt>Freigegeben</dt><dd>{amount(row.released)}</dd></div>
        <div><dt>Ausgegeben</dt><dd>{amount(row.issued)}</dd></div>
        <div><dt>Noch reserviert</dt><dd>{amount(row.quantity)}</dd></div>
      </dl>
      {active ? <div className="stock-pair">
        <div className="stock-offer">
          <div className="stock-figure">Noch zu kommissionieren<strong>{amount(open)}</strong></div>
          {writable && open !== '0' && <div className="org-actions">
            <button type="button" className="craft-action primary" aria-disabled={busy}
              onClick={busy ? undefined : () => choose('pick')}>Kommissionieren</button>
            <ActionButton disabled={busy} onClick={() => choose('release')}>Freigeben</ActionButton>
          </div>}
        </div>
        <div className="stock-offer">
          <div className="stock-figure">Zur Ausgabe bereit<strong>{amount(row.picked)}</strong></div>
          {writable && row.picked !== '0' && <div className="org-actions">
            {post && <ActionButton disabled={busy} onClick={() => choose('issue')}>Ausgeben</ActionButton>}
            <ActionButton disabled={busy} onClick={() => choose('put-back')}>Zurücklegen</ActionButton>
          </div>}
        </div>
      </div> : <p>Alle Mengen wurden ausgegeben oder freigegeben.</p>}
      {active && <p className="crm-muted">{!writable ? 'Für dieses Lager haben Sie Lesezugriff.'
        : post ? 'Bereitgestelltes Material bleibt bis zur Ausgabe im Eigenbestand.'
          : 'Für die Ausgabe ist zusätzlich das Recht zum Buchen von Beständen erforderlich.'}</p>}
    </Panel>
    <Panel titleId="reservation-history" title="Verlauf" icon={History}>
      <p className="crm-muted" ref={marker} tabIndex={-1} role="status">{steps.length} von {row.revision} Schritten geladen</p>
      <RecordTable entries={steps} rowKey={step => step.revision} caption="Schritte der Reservierung" columns={[
        { label: 'Schritt', render: step => <span className="stock-item"><strong>{stepNames[step.action]}</strong>
          <small>{evidenceTime(step.recordedAt)}</small></span> },
        { label: 'Begründung', size: 'wide', render: step => step.reason },
        { label: 'Menge', numeric: true, render: step => amount(step.quantity) },
        { label: 'Abgang im Journal', render: step => step.movement ? stock.warehouse + ' / ' + step.movement : '–' }
      ]} />
      {detail.earlier && <ActionButton disabled={busy} onClick={earlier}>Ältere Schritte laden</ActionButton>}
    </Panel>
  </>;
}
