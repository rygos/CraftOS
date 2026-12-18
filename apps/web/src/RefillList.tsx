import { useState } from 'react';
import { ArrowRightLeft, ChevronDown, ChevronUp, PackageOpen } from 'lucide-react';
import { ActionButton, Panel } from './design';
import { RecordTable } from './RecordTable';
import { decimalText } from './stock';
import { labelOf, type StoredArticle, type WarehouseView } from './warehouses';

type Props = { view: WarehouseView; busy: boolean; refill: (item: StoredArticle) => void };
const status = {
  ready: 'Vollständig', partial: 'Teilmenge', restricted: 'Kein Buchungsrecht',
  unavailable: 'Keine freie Quelle', safety: 'Freigabe fehlt'
};

export function RefillList({ view, busy, refill }: Props) {
  const [expanded, setExpanded] = useState(true);
  const rows = view.items.flatMap(item => item.refill ? [{ item, stock: item.stock, advice: item.refill }] : []);
  rows.sort((a, b) => Number(!!b.advice.source) - Number(!!a.advice.source) ||
    a.stock.article.name.localeCompare(b.stock.article.name, 'de'));
  const available = rows.filter(row => row.advice.source).length;
  const Toggle = expanded ? ChevronUp : ChevronDown;
  const caption = rows.length ? [rows.length + ' unter Soll', available + ' mit Quelle', 'Alle Plätze'].join(' · ')
    : !view.items.length ? 'Für dieses Lager sind noch keine Artikel eingerichtet.'
      : view.items.some(item => item.stock.limits.enabled) ? 'Kein Fehlbestand bei den geladenen Artikeln mit aktivem Zielbestand.'
        : 'Für die geladenen Artikel ist kein Zielbestand aktiv.';
  return <Panel titleId="refill-list" title="Nachfüllvorschläge" icon={PackageOpen} caption={caption}
    actions={rows.length > 0 && <ActionButton aria-expanded={expanded} disabled={busy} onClick={() => setExpanded(!expanded)}>
      <Toggle size={16} aria-hidden="true" />{expanded ? 'Vorschläge ausblenden' : 'Vorschläge anzeigen'}</ActionButton>}>
    {view.next && <p className="crm-muted">{view.items.length} von {view.warehouse.accounts} Artikeln geprüft.
      Laden Sie weitere Artikel am Ende der Bestandsliste.</p>}
    {expanded && rows.length > 0 && <div className="refill-lines">
      <RecordTable entries={rows} rowKey={({ stock }) => stock.id} caption="Nachfüllbedarf für alle Plätze" columns={[
        { label: 'Artikel', render: ({ stock }) => <span className="stock-item">{stock.article.name}
          <small>{labelOf(stock)}</small></span> },
        { label: 'Verfügbar', numeric: true, render: ({ stock }) => <span className="stock-item">
          {decimalText(stock.available)} {stock.unit}<small>Soll {decimalText(stock.limits.target)} {stock.unit}</small></span> },
        { label: 'Fehlmenge', numeric: true, render: ({ stock, advice }) => <strong>{decimalText(advice.missing)} {stock.unit}</strong> },
        { label: 'Quelllager', render: ({ advice }) => advice.source ? <span className="stock-item">
          {advice.source.name}<small>{advice.source.warehouse}</small></span> : status[advice.status] },
        { label: 'Vorschlag', numeric: true, render: ({ stock, advice }) => advice.source ? <span className="stock-item">
          <strong>{decimalText(advice.source.quantity)} {stock.unit}</strong>
          {advice.status === 'partial' && <small>Teilmenge</small>}</span> : '–' },
        { label: 'Umlagerung', render: ({ stock, advice, item }) => advice.source ?
          <ActionButton disabled={busy} aria-label={'Nachfüllen · ' + stock.article.name + ' · ' + labelOf(stock)}
            onClick={() => refill(item)}><ArrowRightLeft size={16} aria-hidden="true" />Nachfüllen</ActionButton> : '–' }
      ]} />
    </div>}
  </Panel>;
}
