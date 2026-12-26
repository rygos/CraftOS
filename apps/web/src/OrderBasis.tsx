import { ArrowLeft, ClipboardCheck, FileCheck2, ListChecks } from 'lucide-react';
import { Panel, Tag } from './design';
import type { Conversion } from './orderBasis';
import { orderPattern } from './OrderNumberEntry';
import { display, unitPrice } from './prices';
import { labels } from './quotes';
import { date, field, when } from './sales';

const addressTypes: Record<string, string> = {
  billing: 'Rechnungsanschrift', delivery: 'Lieferanschrift', property: 'Objektanschrift', site: 'Baustellenanschrift'
};

export function OrderBasis({ current, busy, back, create }: {
  current: Conversion; busy: boolean; back: () => void; create?: (number?: string) => void;
}) {
  const { terms, order, convertedBy, canCreate } = current;
  return <div className="crm-stack">
    <div className="org-actions">
      <button type="button" className="craft-link" disabled={busy} onClick={back}>
        <ArrowLeft size={17} aria-hidden="true" />{create ? 'Zur Freigabe' : 'Zum Vorgang'}
      </button>
    </div>
    <div className="work-pair">
      <Panel titleId="agreed-order" title={order ? 'Auftrag ' + order.number : 'Auftrag vorbereiten'} focusOnOpen
        key={order?.id ?? 'prepare'} icon={ClipboardCheck} caption={terms.company}
        actions={<Tag tone="success">{order ? 'Auftrag angelegt' : 'Angebot angenommen'}</Tag>}>
        <div className="crm-stack">
          <h3 lang={terms.language}>{terms.title}</h3>
          <dl className="crm-facts">
            <div><dt>Kunde</dt><dd>{terms.customerNumber} · {terms.customerName}</dd></div>
            <div><dt>Vereinbarte Variante</dt><dd lang={terms.language}>{terms.variant}</dd></div>
            <div><dt>Angenommen am</dt><dd>{when(terms.acceptedAt)}</dd></div>
          </dl>
          <div className="tenant-row">
            <h3 className="panel-identity"><ListChecks size={18} aria-hidden="true" />Vereinbarte Leistungen</h3>
            <strong className="quote-total">{display(terms.net)} {terms.currency} netto</strong>
          </div>
          <ol className="quote-lines">{terms.items.map((line, index) => <li key={line.id} className="tenant-row">
            <div className="org-unit">
              <strong lang={terms.language}>{index + 1}. {line.name}</strong>
              <small>{labels[line.kind]} {line.group}{line.package && ' · ' + line.package}</small>
              <span>{display(line.quantity)} {line.unit} × {unitPrice(line.unitNet)} {terms.currency}</span>
            </div>
            <strong>{display(line.net)} {terms.currency}</strong>
          </li>)}</ol>
          {terms.packages.length > 0 && <div>
            <h3>In der Summe enthaltene Pakete</h3>
            <ul>{terms.packages.map(row => <li className="tenant-row" key={row.name}>
              <span lang={terms.language}>{row.name}</span><strong>{display(row.net)} {terms.currency}</strong>
            </li>)}</ul>
          </div>}
          <p className="crm-muted">Die Beträge sind netto. Nicht gewählte Optionen und Alternativen entfallen.</p>
        </div>
      </Panel>
      <Panel icon={FileCheck2} titleId="order-source" title={'Angebot · Stand ' + terms.revision}
        caption={'Vom ' + date(terms.issued) + ' · gültig bis ' + date(terms.validUntil)}>
        <div className="crm-stack">
          <h3>Empfänger</h3>
          <p className="sales-text">{terms.recipient}</p>
          <details className="account-details">
            <summary>Absender und Angebotsbedingungen</summary>
            <p className="sales-text">{terms.header}</p>
            <p className="sales-text" lang={terms.language}>{terms.introduction}</p>
          </details>
          {terms.addresses.length > 0 && <details className="account-details">
            <summary>Übernommene Anschriften</summary>
            <ul>{terms.addresses.map(address => <li key={address.id}>
              <strong>{addressTypes[address.kind] ?? 'Anschrift'}</strong>
              <p>{address.street}, {address.postalCode} {address.city}, {address.country}</p>
            </li>)}</ul>
          </details>}
          <details className="account-details">
            <summary>Verknüpfungen und Prüfsumme</summary>
            <dl className="receipt-ids">
              <div><dt>Angebot</dt><dd>{terms.quoteId}</dd></div>
              <div><dt>Freigabe</dt><dd>{terms.releaseId}</dd></div>
              <div><dt>Annahme</dt><dd>{terms.acceptanceId}</dd></div>
              <div><dt>Angebotsdaten (SHA-256)</dt><dd>{terms.digest}</dd></div>
              {order && <div><dt>Auftrag</dt><dd>{order.id}</dd></div>}
              {convertedBy && <div><dt>Erfasst durch</dt><dd>{convertedBy}</dd></div>}
            </dl>
          </details>
          {order ? <p>Am {when(order.occurredAt)} aus Stand {terms.revision} übernommen.
            Der Auftrag steht auch in der Kundenakte unter „Aktivitäten und Vertrieb“.</p> :
            current.numberExhausted ? <p>Der automatische Nummernkreis ist ausgeschöpft.
              Eine Übernahme ist erst mit manueller Nummernvergabe möglich.</p> :
            canCreate && create ? <form className="crm-stack" autoComplete="off" onSubmit={event => {
              event.preventDefault();
              create(current.numberMode === 'manual' ? field(new FormData(event.currentTarget), 'number') : undefined);
            }}>
              <p>Übernommen werden die gewählte Variante, Kundendaten und Anschriften aus der Annahme.</p>
              {current.numberMode === 'manual' ?
                <label>Auftragsnummer<input name="number" maxLength={32} pattern={orderPattern} required disabled={busy} /></label>
                : <p>Eine Auftragsnummer wird automatisch vergeben.</p>}
              <button type="submit" className="craft-action primary" disabled={busy}>
                <ClipboardCheck aria-hidden="true" size={17} />Auftrag anlegen
              </button>
            </form> : <p>Für das Anlegen eines Auftrags ist das Bearbeitungsrecht für Aufträge erforderlich.</p>}
        </div>
      </Panel>
    </div>
  </div>;
}
