import { TermsNote } from './PaymentPlanFields';
import { correctionNames, documentAmounts } from './corrections';
import { TaxBreakdown, TaxReview } from './InvoiceTax';
import { costLabels, type Split } from './invoiceTax';
import { ArrowDownToLine, FileText } from 'lucide-react';
import { address, channels, eur, type Order, type Party, type Route, type Terms } from './billing';
import { Panel, Tag } from './design';
import { StageSummary } from './InvoiceProgress';
import { date, when } from './sales';

export function InvoiceParty({ party, route }: { party: Party; route?: Route | null }) {
  return <div className="org-unit">
    <strong>{party.name}</strong>
    <span>{address(party.address)}</span>
    <small>{party.number} · {party.customerId === party.recipientId ? 'Auftraggeber' : 'Abweichender Rechnungsempfänger'}</small>
    {route && <>
      <span>{channels[route.kind]}</span>
      <span>{route.email}</span>
      {route.kind !== 'b2c' && <span>{route.kind === 'b2g' ? 'Leitweg-ID' : 'Käuferreferenz'} · {route.buyerReference}</span>}
      {route.vendorNumber && <small>Lieferant {route.vendorNumber}</small>}
      <details>
        <summary>Empfängerprüfung · Stand {route.revision}</summary>
        <span>{route.evidence}</span>
        <small>{when(route.verifiedAt)} · Konto {route.verifiedBy}</small>
      </details>
    </>}
  </div>;
}

export function BillAmounts({ order, totals, split }: { order: Order; totals?: Terms['totals']; split?: Split }) {
  return <div className="bill-amounts">
    <ol aria-label="Vereinbarte Positionen">
      {order.lines.map((line, i) => {
        const selected = split?.selection.lines[i];
        return <li key={i} className="bill-line">
        <div className="org-unit"><strong>{i + 1}. {line.name}</strong>
          <small>{line.quantity.replace('.', ',')} {line.unit}</small>
          {selected && <small>{selected.basisPoints > 0 && selected.basisPoints / 100 + ' % USt.'}
            {selected.cost !== 'other' && (selected.basisPoints ? ' · ' : '') + costLabels[selected.cost]}</small>}
        </div>
        <span>{eur(line.net)}</span>
        </li>;
      })}
    </ol>
    <div className="bill-line"><span>Nettosumme</span><strong>{eur(order.net)}</strong></div>
    {totals && <>
      {split ? <TaxBreakdown split={split} /> :
        <div className="bill-line"><span>Umsatzsteuer {totals.rate} %</span><span>{eur(totals.tax)}</span></div>}
      <div className="bill-line bill-total"><strong>{totals.rate === '0' ? 'Rechnungsbetrag' : 'Bruttobetrag'}</strong><strong>{eur(totals.gross)}</strong></div>
    </>}
  </div>;
}

export function InvoiceSummary({ terms, status, focus, titleId }: {
  terms: Terms; status: string; focus?: boolean; titleId: string;
}) {
  const { order, rule, route, correction } = terms;
  const credit = correction?.kind === 'cancellation';
  return <Panel titleId={titleId} title={terms.subject} icon={FileText} focusOnOpen={focus}
    caption={order.number + ' · Vertrag ' + order.edition + (order.title !== terms.subject ? ' · ' + order.title : '')}
    actions={<Tag>{status}</Tag>}>
    <div className="invoice-addresses">
      <div className="org-unit">
        <h3>Absender</h3>
        <strong>{rule.seller.name}</strong>
        <span>{address(rule.seller.address)}</span>
        <span>{rule.seller.vatId}</span>
        <small>{rule.seller.email} · {rule.seller.phone}</small>
      </div>
      <div className="org-unit">
        <h3>Rechnungsempfänger</h3>
        <InvoiceParty party={route.party} route={route} />
        {terms.orderReference && <small>Bestellung {terms.orderReference}</small>}
      </div>
    </div>
    <div className="bill-context">
      <div><small>{terms.months ? 'Erste Leistung' : terms.settlement?.kind === 'advance' ? 'Geplant für' : 'Leistungsdatum'}</small><strong>{date(terms.serviceDate)}</strong></div>
      <div><small>Zahlungsziel</small><strong>{credit ? 'Entfällt' : terms.plan?.instalments ? 'Ratenplan' : rule.paymentDays + ' Tage'}</strong></div>
      <div><small>Regel</small><strong>{rule.version} · Stand {rule.revision}</strong></div>
    </div>
    <TermsNote plan={terms.plan} />
    {correction && <div className="tax-note">
      <strong>{correctionNames[correction.kind]} zu {correction.source.number} vom {date(correction.source.issuedOn)}</strong>
      {correction.cancellation && <small>Nach Storno {correction.cancellation.number} vom {date(correction.cancellation.issuedOn)}</small>}
      {credit && <small>Der Gegenbeleg hebt die Forderung bei Ausstellung vollständig auf.</small>}
    </div>}
    {terms.note && <p>{terms.note}</p>}
    {terms.settlement ? <>
      <StageSummary terms={terms} />
      <details>
        <summary>Vereinbarte Positionen des gesamten Auftrags</summary>
        <BillAmounts order={order} />
      </details>
    </> : <BillAmounts {...documentAmounts(terms)} />}
    {correction && <details>
      <summary>Unveränderter Auftrag · {eur(order.net)} netto</summary>
      <BillAmounts order={order} />
    </details>}
    <TaxReview terms={terms} />
    <div className="invoice-company"><ArrowDownToLine size={16} aria-hidden="true" />
      {rule.autoDispatch ? 'Automatische' : 'Manuelle'} Zustellung ins Testpostfach</div>
    {!credit && <small>IBAN {rule.seller.iban} · Kein echter Versand</small>}
    {terms.propertyService && route.kind === 'b2c' && <small>Hinweis zur Aufbewahrung im PDF enthalten.</small>}
  </Panel>;
}
