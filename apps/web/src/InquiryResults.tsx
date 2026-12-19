import { useEffect, useState } from 'react';
import { ChartNoAxesColumn, Clock3 } from 'lucide-react';
import { Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { money } from './contracts';
import { display, unitPrice } from './prices';
import { currentOffers, type Answer, type Snapshot } from './inquiries';

const problems = {
  expired: 'Stand abgelaufen', timeout: 'Zeitüberschreitung', invalid: 'Antwort unpassend',
  changed: 'Lieferant geändert', unavailable: 'Nicht erreichbar',
};
const time = new Intl.DateTimeFormat('de-DE', { timeStyle: 'medium' });
const day = new Intl.DateTimeFormat('de-DE', { dateStyle: 'medium' });

function elapsed(snapshot: Snapshot) {
  return Math.max(0, Date.now() - snapshot.started, performance.now() - snapshot.monotonic);
}

function Stock({ offer, unit }: { offer: NonNullable<Answer['offer']>; unit: string }) {
  return <div className="purchase-line purchase-amount">
    <strong>{display(offer.available)} {unit}</strong>
    <Tag tone={offer.complete ? 'success' : 'warning'}>
      {offer.complete ? 'Vollständig' : offer.available === '0' ? 'Kein Bestand' : 'Teilmenge'}</Tag>
  </div>;
}

export function InquiryResults({ snapshot }: { snapshot: Snapshot }) {
  const { comparison } = snapshot;
  const { quantity, unit, currency } = comparison;
  const [age, setAge] = useState(() => elapsed(snapshot));
  const { answers, cheapest, count } = currentOffers(snapshot, snapshot.started + age, snapshot.monotonic + age);
  const valid = answers.filter(row => row.offer).length;
  useEffect(() => {
    if (!valid) return;
    const update = () => setAge(previous => Math.max(previous, elapsed(snapshot)));
    const ticker = window.setInterval(update, 1000);
    document.addEventListener('visibilitychange', update);
    window.addEventListener('pageshow', update);
    return () => {
      window.clearInterval(ticker);
      document.removeEventListener('visibilitychange', update);
      window.removeEventListener('pageshow', update);
    };
  }, [snapshot, valid]);

  return <Panel titleId="inquiry-results" title={'Vergleich für ' + display(quantity) + ' ' + unit}
    icon={ChartNoAxesColumn} caption={'Nettopreise in ' + currency + ' · Angaben verfallen nach zwei Minuten.'}>
    <div className={valid ? 'inquiry-summary' : 'inquiry-alert'} role="status">
      {valid ? <span>{valid} von {answers.length} mit Preis und Bestand · {count} vollständig lieferbar</span>
        : <strong>Keine aktuellen Angebote verfügbar</strong>}
      {cheapest && <strong>Vollständig ab {money(cheapest, currency)}</strong>}
    </div>
    <RecordTable caption="Preise und Verfügbarkeit je Lieferant" entries={answers} rowKey={row => row.requestId}
      columns={[
        { label: 'Lieferant', render: ({ supplier, problem }) => <div className="purchase-line">
          {supplier.name}<small>{supplier.article} · {supplier.source === 'test' ? 'Testdaten' : 'Direktabfrage'}</small>
          {problem && <Tag tone="warning">{problems[problem]}</Tag>}</div> },
        { label: 'Bestand', numeric: true, render: ({ offer }) =>
          offer ? <Stock offer={offer} unit={unit} /> : '–' },
        { label: 'Preis je ' + unit, numeric: true, render: ({ offer }) => offer ?
          <div className="purchase-line purchase-amount">{unitPrice(offer.unitNet)} {currency}
            {(offer.pack !== unit || offer.priceQuantity !== 1) &&
              <small>{unitPrice(offer.netPrice)} {currency} je {offer.priceQuantity} {offer.pack}
                {offer.pack !== unit && ' (' + display(offer.baseQuantity) + ' ' + unit + ')'}</small>}</div> : '–' },
        { label: 'Gesamt netto', numeric: true, render: ({ offer }) => offer ?
          <div className="purchase-line purchase-amount"><strong>{money(offer.totalNet, currency)}</strong>
            {count > 1 && offer.complete && offer.totalNet === cheapest && <Tag tone="success">Bestpreis</Tag>}</div> : '–' },
        { label: 'Datenstand', numeric: true, render: ({ offer }) => offer ?
          <div className="purchase-line purchase-amount">
            <time dateTime={offer.asOf}>{time.format(new Date(offer.asOf))}</time>
            <small>{day.format(new Date(offer.asOf))}</small></div> : '–' },
      ]} />
    {valid < answers.length && <div className="inquiry-alert"><Clock3 size={18} aria-hidden="true" />
      {answers.some(row => row.problem === 'changed') ? 'Bitte wählen Sie den Artikel erneut aus. Die Lieferantendaten haben sich geändert.'
        : 'Für fehlende oder abgelaufene Angaben bitte die Preise erneut abrufen.'}</div>}
    {!!valid && <p className="crm-muted">Die Summe gilt für die gesamte angefragte Menge, auch bei Teilverfügbarkeit.
      Die Abfrage reserviert keinen Bestand und löst keine Bestellung aus.</p>}
  </Panel>;
}
