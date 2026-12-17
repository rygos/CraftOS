import { useState } from 'react';
import { BadgeEuro, Landmark, Wallet } from 'lucide-react';
import { eur, type BillingControls, type FileState, type Terms } from './billing';
import { Panel, Tag } from './design';
import { normalizedAmount, stageNames, type Account, type Stage } from './progressBilling';
import { RecordTable } from './RecordTable';
import { date, when } from './sales';

export function StageAmounts({ kind, net, closed, credit, totals }: {
  kind: Stage; net: string; closed: string; credit: string; totals: Terms['totals'];
}) {
  return <div className="bill-amounts">
    <div className="bill-line"><strong>{kind === 'advance' ? 'Anzahlung netto' : 'Leistungsstand netto'}</strong>
      <strong>{eur(net)}</strong></div>
    {closed !== '0.00' && <div className="bill-line"><span>Davon in Teilrechnungen</span><span>− {eur(closed)}</span></div>}
    <div className="bill-line"><span>Für diesen Beleg netto</span><span>{eur(totals.net)}</span></div>
    {totals.rate === '0' ? <small>Ohne gesonderten Steuerausweis</small> :
      <div className="bill-line"><span>Umsatzsteuer {totals.rate} %</span><span>{eur(totals.tax)}</span></div>}
    <div className="bill-line"><span>Bruttobetrag</span><span>{eur(totals.gross)}</span></div>
    <div className="bill-line"><span>Angerechnete Zahlungen</span><span>{credit !== '0.00' && '− '}{eur(credit)}</span></div>
    <div className="bill-line bill-total"><strong>Zahlbetrag dieses Belegs</strong><strong>{eur(totals.payable)}</strong></div>
  </div>;
}

export function StageSummary({ terms }: { terms: Terms }) {
  const stage = terms.settlement;
  if (!stage) return null;
  return <div className="crm-stack">
    <div className="org-unit">
      <h3>{stageNames[stage.kind]}</h3>
      <span>{stage.description}</span>
      {terms.tax?.groups[0].legalText && <strong>{terms.tax.groups[0].legalText}</strong>}
      <small>Auftrag gesamt · {eur(terms.order.net)} netto</small>
    </div>
    <StageAmounts kind={stage.kind} net={stage.cumulativeNet} closed={stage.closedNet}
      credit={stage.creditGross} totals={terms.totals} />
    {stage.separateOpenGross !== '0.00' && <p>Zusätzlich aus Teilrechnungen offen · {eur(stage.separateOpenGross)}.
      Zusammen zum Zeitpunkt dieser Fassung {eur(stage.openGross)}.</p>}
    {stage.previous.length > 0 && <details>
      <summary>Vorbelege und Steueranteile · {stage.previous.length}</summary>
      <div className="org-unit">
        <strong>In diesem Beleg angerechnet</strong>
        <span>{eur(stage.creditNet)} netto + {eur(stage.creditTax)} Umsatzsteuer = {eur(stage.creditGross)} brutto</span>
      </div>
      {stage.previous.map(item => <div key={item.id} className="org-unit">
        <strong>{stageNames[item.kind]} · {item.number}</strong>
        <small>{date(item.issuedOn)} · Zahlungseingang {eur(item.paidGross)}, davon {eur(item.paidTax)} Steuer</small>
      </div>)}
    </details>}
  </div>;
}

type Props = BillingControls & { data: FileState; update: (file: FileState) => void };

function PaymentForm({ account, controls }: { account: Account; controls: Props }) {
  const { busy, index, path, data, api, run, update } = controls;
  const [requestId] = useState(() => crypto.randomUUID());
  const available = account.items.filter(row => row.openGross !== '0.00' && !row.superseded);
  const [invoiceId, select] = useState(available.at(-1)?.id);
  const active = available.find(item => item.id === invoiceId);
  const [input, setInput] = useState('');
  const [expanded, setExpanded] = useState(false);
  const [reference, setReference] = useState('');
  const [paidOn, setPaidOn] = useState(index.today);
  if (!index.rights.recordPayments || !active) return null;
  const amount = normalizedAmount(input);
  const valid = amount && BigInt(amount.replace('.', '')) <= BigInt(active.openGross.replace('.', ''));
  if (!expanded) return <button className="craft-action" type="button" disabled={busy} onClick={() => setExpanded(true)}>
    <Landmark size={16} aria-hidden="true" />Zahlung erfassen</button>;
  return <form className="crm-stack" autoComplete="off" onSubmit={event => {
    event.preventDefault();
    if (!valid) return;
    const form = new FormData(event.currentTarget);
    const body = { requestId, invoiceId, amount, balanceDigest: account.digest, reference: reference.trim(),
      paidOn, confirmed: form.has('confirmed') };
    void run(async () => update(await api<FileState>(path + '/files/' + data.id + '/payments', 'POST', body)),
      'Zahlungseingang erfasst.', 'Bitte Datum, Betrag und eindeutige Zahlungsreferenz prüfen. Aktualisieren Sie den Vorgang bei neuen Zahlungen.');
  }}>
    <h3>Zahlungseingang</h3>
    <div className="invoice-fields">
      <label>Offener Beleg<select value={invoiceId} onChange={event => { select(event.target.value); setInput(''); setPaidOn(index.today); }}>
        {available.map(row => <option value={row.id} key={row.id}>{row.number}</option>)}
      </select></label>
      <label>Eingang am<input key={invoiceId} type="date" name="paidOn" required min={active.issuedOn}
        max={index.today} value={paidOn} onChange={event => setPaidOn(event.target.value)} /></label>
      <label>Bezahlt in Euro<input inputMode="decimal" required value={input} placeholder="0,00"
        onChange={event => setInput(event.target.value)} aria-invalid={Boolean(input && !valid)} maxLength={20} /></label>
      <label>Zahlungsreferenz<input name="reference" required maxLength={80}
        value={reference} onChange={event => setReference(event.target.value)} placeholder="z. B. TEST-2026-01" /></label>
    </div>
    <small>{stageNames[active.kind]} · {eur(active.openGross)} offen</small>
    {input && !valid && <small role="alert">Bitte einen positiven Betrag bis {eur(active.openGross)} mit höchstens zwei Nachkommastellen eingeben.</small>}
    <small>Je Zahlung eine eigene Referenz aus Buchstaben, Ziffern, Punkt, Bindestrich, Unterstrich oder Schrägstrich.
      In der Vorschau nur Beispieldaten verwenden.</small>
    <label key={[invoiceId, input, reference, paidOn].join('|')} className="quote-check"><input name="confirmed" type="checkbox" required />
      Ich habe den Eingang und die Zuordnung zum Beleg geprüft. Es wird keine Überweisung ausgelöst.</label>
    <div className="org-actions">
      <button className="craft-action primary" disabled={busy || !valid}>Zahlung speichern</button>
      <button className="craft-action" type="button" disabled={busy} onClick={() => { setInput(''); setReference(''); setPaidOn(index.today); setExpanded(false); }}>Abbrechen</button>
    </div>
  </form>;
}

export function PaymentStatus(props: Props) {
  const account = props.data.balance;
  if (!account?.items.length) return null;
  const paid = Number(account.paidGross);
  const due = Number(account.openGross);
  return <Panel titleId="payment-overview" title="Zahlungsstand" icon={Wallet}
    caption="Aktueller Stand der ausgestellten Rechnungen" actions={<Tag tone={due ? 'warning' : 'success'}>
      {due ? 'Zahlung offen' : 'Ausgeglichen'}</Tag>}>
    <div className="bill-context">
      <div><small>Bezahlt</small><strong>{eur(account.paidGross)}</strong></div>
      <div><small>Offen insgesamt</small><strong>{eur(account.openGross)}</strong></div>
      <div><small>Davon Teilrechnungen</small><strong>{eur(account.separateOpenGross)}</strong></div>
    </div>
    <progress className="payment-progress" value={paid} max={paid + due} aria-label="Bezahlter Anteil der abgerechneten Summe"
      aria-valuetext={eur(account.paidGross) + ' bezahlt, ' + eur(account.openGross) + ' noch offen'} />
    <PaymentForm key={account.digest} controls={props} account={account} />
    <a className="craft-link" href="#account-balance">Zum Auftragskonto</a>
  </Panel>;
}

export function PaymentPanel(props: Props) {
  const account = props.data.balance;
  if (!account?.items.length) return null;
  return <Panel titleId="account-balance" title="Auftragskonto" icon={BadgeEuro}
    caption={props.data.terms.order.number + ' · ' + props.data.terms.order.title}>
    <RecordTable entries={account.items} caption="Abrechnung nach Beleg" rowKey={row => row.id} columns={[
      { label: 'Beleg', size: 'wide', render: row => <div className="org-unit"><strong>{stageNames[row.kind]}</strong>
        <small>{row.number} · {date(row.issuedOn)}</small></div> },
      { label: 'Zahlbetrag bei Ausgabe', numeric: true, render: row => eur(row.totals.payable) },
      { label: 'Eingang', numeric: true, render: row => eur(row.paidGross) },
      { label: 'Noch offen', numeric: true, render: row => row.superseded ? <Tag>Abgelöst</Tag> :
        row.openGross === '0.00' ? <Tag tone="success">Bezahlt</Tag> : <strong>{eur(row.openGross)}</strong> },
    ]} />
    {account.items.some(item => item.superseded) && <small>Eine neue Abrechnung ersetzt die bisherige Zahlungsanforderung.
      Für abgeschlossene Teilleistungen bleibt der Rest separat offen.</small>}
    {account.payments.length > 0 && <details>
      <summary>Zahlungseingänge · {account.payments.length}</summary>
      {[...account.payments].reverse().map(payment => <div key={payment.id} className="org-unit">
        <strong>{date(payment.paidOn)} · {eur(payment.amount)} · {payment.reference}</strong>
        <span>{account.items.find(row => row.id === payment.invoiceId)?.number}</span>
        <small>Erfasst am {when(payment.occurredAt)} · Konto {payment.actorId}</small>
      </div>)}
    </details>}
  </Panel>;
}
