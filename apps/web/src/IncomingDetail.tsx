import { BadgeCheck, CircleAlert, ClipboardCheck, Download, FileText, ShoppingCart } from 'lucide-react';
import { useState } from 'react';
import { address, eur, type BillingControls } from './billing';
import { Panel, Tag } from './design';
import { describeQuantity, priceBase, fileName, formats, issues, profiles, showRate, type IncomingFile, type Purchase,
  type ReceivedInvoice, type ReceivedParty } from './electronic';
import { saveFile } from './files';
import { date, when } from './sales';

function Party({ title, data }: { title: string; data: ReceivedParty }) {
  return <div className="org-unit">
    <small>{title}</small>
    <strong>{data.name}</strong>
    <span>{address(data.address)}</span>
    <span>{data.email}</span>
    {data.vatId && <span>USt-IdNr. {data.vatId}</span>}
    {data.code && <small>Kennung {data.code}</small>}
  </div>;
}

function Extract({ bill }: { bill: ReceivedInvoice }) {
  return <Panel titleId="incoming-document" icon={FileText} title={bill.number}
    caption={bill.type === '326' ? 'Teilbetrag · Daten aus der Rechnungsdatei' : 'Daten aus der Rechnungsdatei'}>
    <div className="bill-context">
      <div><small>Ausgestellt</small><strong>{date(bill.issuedOn)}</strong></div>
      <div><small>{bill.planned ? 'Leistung geplant' : 'Leistungsdatum'}</small><strong>{date(bill.serviceDate)}</strong></div>
      <div><small>Zahlbar bis</small><strong>{date(bill.dueOn)}</strong></div>
    </div>
    <div className="invoice-addresses">
      <Party title="Lieferant" data={bill.seller} />
      <Party title="Empfänger" data={bill.buyer} />
    </div>
    <div className="org-unit">
      <small>Kontakt · {bill.contact} · {bill.phone}</small>
      <span>Käuferreferenz {bill.buyerReference}{bill.salesOrder && ' · Auftrag ' + bill.salesOrder}</span>
      {bill.note && <span>{bill.note}</span>}
      {bill.previous.map(entry => <small key={entry.number}>Vorbeleg {entry.number} vom {date(entry.issuedOn)}</small>)}
    </div>
    <div className="bill-amounts">
      <h3>Positionen</h3>
      <ol>{bill.lines.map(row => <li className="bill-line" key={row.id}>
        <div className="org-unit">
          <strong>{row.id} · {row.name}</strong>
          <small>{describeQuantity(row.quantity, row.unit)} · {showRate(row.category, row.rate)}</small>
          {row.basis !== row.quantity && <small>{priceBase(row.price)} je {describeQuantity(row.basis, row.unit)}</small>}
        </div>
        <strong>{eur(row.net)}</strong>
      </li>)}</ol>
      <div className="bill-line"><span>Nettosumme</span><strong>{eur(bill.net)}</strong></div>
      {bill.groups.map(group => <div key={group.category + group.rate} className="bill-line">
        <div className="org-unit">
          <span>Steuer · {showRate(group.category, group.rate)} auf {eur(group.net)}</span>
          {group.legalText && <small>{group.legalText}</small>}
        </div><span>{eur(group.tax)}</span>
      </div>)}
      <div className="bill-line"><span>Bruttosumme</span><strong>{eur(bill.gross)}</strong></div>
      {bill.prepaid !== '0.00' && <div className="bill-line"><span>Angerechnet</span><span>− {eur(bill.prepaid)}</span></div>}
      <div className="bill-line bill-total"><strong>Zahlbetrag</strong><strong>{eur(bill.payable)}</strong></div>
    </div>
    <details>
      <summary>Zahlungsangaben aus der Datei</summary>
      <div className="org-unit">
        <strong>Bankverbindung separat prüfen</strong>
        <span>IBAN {bill.iban}</span><span>Verwendungszweck {bill.paymentReference}</span>
        {bill.paymentTerms && <span>Zahlungsbedingungen aus der Datei · {bill.paymentTerms}</span>}
        <small>Der Import löst keine Zahlung aus.</small>
      </div>
    </details>
  </Panel>;
}

type Props = { initial: IncomingFile; controls: BillingControls; changed: () => void };
export function IncomingDetail({ initial, controls, changed }: Props) {
  const { busy, index: { rights }, run, file, path, api } = controls;
  const [data, setData] = useState(initial);
  const { inspection, transfer } = data;
  const bill = inspection.invoice;
  const route = path + '/incoming/' + data.id;
  const accepted = inspection.status === 'checked' && bill;
  const report = <Panel titleId="incoming-report" title="Prüfbericht" icon={accepted ? BadgeCheck : CircleAlert}
    focusOnOpen caption={inspection.profile ? profiles[inspection.profile] : formats[data.format]}
    actions={<Tag tone={accepted ? 'success' : 'danger'}>{accepted ? 'Technisch geprüft' : 'Gesperrt'}</Tag>}>
    <strong>{issues[inspection.reason]}</strong>
    {accepted ? <>
      <div className="bill-context">
        <div><small>Bestellung</small><strong>{bill.orderReference ?? 'Nicht angegeben'}</strong></div>
        <div><small>Zahlbetrag</small><strong>{eur(bill.payable)}</strong></div>
      </div>
      <small>Pflichtfelder, Empfänger, Positionen, Steuer und Summen geprüft. Inhalt, Leistung und Bankverbindung
        müssen Sie gesondert prüfen.{data.format === 'zugferd' && ' Maßgeblich für diese Ansicht ist die eingebettete XML-Datei. Vergleichen Sie die sichtbaren PDF-Angaben.'}</small>
    </> : <span>Die Übergabe an den Einkauf ist gesperrt. Fordern Sie bei Bedarf eine korrigierte Datei an.</span>}
    <details>
      <summary>Archiv und Prüfsummen</summary>
      <div className="org-unit">
        <span>{when(data.receivedAt)} · {data.size.toLocaleString('de-DE')} Byte</span>
        <small>Prüfregeln {data.rules} · Konto {data.receivedBy}</small>
        <small>SHA-256 · Original</small><code>{data.digest}</code>
        {data.xmlDigest && data.xmlDigest !== data.digest && <>
          <small>SHA-256 · factur-x.xml</small><code>{data.xmlDigest}</code>
        </>}
      </div>
    </details>
    {rights.downloadIncoming && (accepted ?
      <button className="craft-action" disabled={busy} onClick={() => void run(async () =>
        saveFile(await file(route + '/original'), fileName(data)), 'Original heruntergeladen.')}>
        <Download size={16} aria-hidden="true" />Original herunterladen</button> :
      <details>
        <summary>Gesperrtes Original sichern</summary>
        <div className="org-unit">
          <small>Nur zur Untersuchung ablegen. Die ungeprüften Inhalte nicht öffnen.</small>
          <button className="craft-action" disabled={busy} onClick={() => void run(async () =>
            saveFile(await file(route + '/original'), fileName(data)), 'Gesperrte Datei unverändert gesichert.')}>
            <Download size={16} aria-hidden="true" />Als BIN-Datei sichern</button>
        </div>
      </details>)}
  </Panel>;

  if (!accepted) return report;
  return <div className="invoice-split incoming-detail">
    <div className="incoming-checks">{report}</div>
    <Extract bill={bill} />
    <div className="incoming-order">
      <Panel titleId="incoming-order" title="Einkauf" icon={ShoppingCart}>
        {transfer ? <div className="org-unit" role="status">
          <Tag tone="success">Übergeben</Tag><strong>Bestellung {transfer.orderReference}</strong>
          <span>{when(transfer.transferredAt)}</span><small>Konto {transfer.transferredBy}</small>
        </div> : !bill.orderReference ? <p>Ohne Bestellnummer in der Rechnung ist keine Übergabe möglich.</p>
          : !rights.transferIncoming ? <p>Zur Übergabe ist eine separate Berechtigung erforderlich.</p> :
          <form className="crm-stack" onSubmit={event => {
            event.preventDefault();
            const confirmed = new FormData(event.currentTarget).has('confirmed');
            void run(async () => {
              const next = await api<Purchase>(route + '/transfer', 'POST',
                { confirmed, digest: data.digest, orderReference: bill.orderReference });
              setData({ ...data, transfer: next });
              changed();
            }, 'Bestellbezug an den Einkauf übergeben.');
          }}>
            <span>Der Einkauf erhält die Rechnungsnummer, den Lieferanten, den Bestellbezug und die Beträge.</span>
            <label className="quote-check"><input name="confirmed" type="checkbox" required />
              Ich habe Bestellung {bill.orderReference}, Lieferant und Beträge mit der Rechnung abgeglichen.</label>
            <button disabled={busy} className="craft-action primary"><ClipboardCheck size={16} aria-hidden="true" />
              An den Einkauf übergeben</button>
          </form>}
      </Panel>
    </div>
  </div>;
}
