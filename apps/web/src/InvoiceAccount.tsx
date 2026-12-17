import { ArrowLeft, Banknote, CalendarDays, CheckCircle2, History, ReceiptText, RefreshCw, Wallet } from 'lucide-react';
import { type BillingControls, type FileState, eur } from './billing';
import { EmptyState, Panel, Tag } from './design';
import { CollectionTools, PaymentTools, type AccountControls } from './InvoicePaymentForms';
import { TermsNote } from './PaymentPlanFields';
import { eventLabels, methods, paymentStates, percentLabel, type PaymentView } from './payments';
import { date, when } from './sales';

type Props = BillingControls & {
  data: FileState; account: PaymentView; update: (file: FileState) => void; close: () => void;
};

function CollectionHistory({ view }: { view: PaymentView }) {
  return <Panel titleId="account-history" title="Zahlungsverlauf" icon={History}
    caption="Jüngste Einträge zuerst · Zahlungen, Vereinbarungen und Zustellnachweise">
    {!view.history.length ? <EmptyState>Für diese Rechnung liegen noch keine Zahlungsvorgänge vor.</EmptyState> :
      <ol className="payment-history">
        {[...view.history].reverse().map(entry =>
          <li key={entry.id}>
            <div className="org-unit">
              <small>{when(entry.occurredAt)} · Nr. {entry.revision}</small>
              <strong>{entry.notice?.subject ?? eventLabels[entry.kind]}{entry.channel && ' · ' + methods[entry.channel]}</strong>
              {entry.reference && <span>{entry.reference} · Zahlungstag {date(entry.paidOn!)}</span>}
              {entry.kind === 'terms' && (entry.plan ? <TermsNote plan={entry.plan} /> : <small>Zahlungsziel der Gesellschaft</small>)}
              {entry.schedule && <span>{[entry.schedule.reminderAfter, entry.schedule.firstAfter, entry.schedule.secondAfter].join(' / ')} Tage nach Fälligkeit</span>}
              {entry.reason && <span>{entry.reason}</span>}
              {entry.notice && <details>
                <summary>Testpostfach und Zustellnachweis</summary>
                <div className="org-unit">
                  <strong>{entry.notice.destination}</strong><span>{entry.notice.message}</span>
                  <span>Fällig am {date(entry.notice.dueOn)} · Stufe {entry.notice.stage}</span>
                  <small>Empfangsnummer {entry.notice.receiptId}</small>
                  <small>SHA-256 · Nachricht</small><code>{entry.notice.digest}</code>
                </div>
              </details>}
              <small>Stichtag {date(entry.businessDate)} · Konto {entry.actorId}</small>
            </div>
            <div className="org-unit">
              {(entry.amount || entry.notice) && <strong>{eur(entry.amount ?? entry.notice!.amount)}</strong>}
              {entry.discount && <small>+ {eur(entry.discount)} Skonto</small>}
            </div>
          </li>)}
      </ol>}
  </Panel>;
}

export default function InvoiceAccount({ data, account, update, close, api, index, path, run, busy }: Props) {
  const { claim, today, active, status, plan } = account;
  const discount = claim.discount;
  const actions: AccountControls = { url: path + '/invoices/' + account.invoiceId + '/account', file: data,
    index, run, api, busy, account, update: view => update({ ...data, account: view }) };
  const metrics = [
    { label: 'Rechnungsbetrag', icon: ReceiptText, amount: claim.gross },
    { label: 'Eingegangen', icon: Banknote, amount: claim.paid },
    { label: 'Offener Rest', icon: Wallet, amount: claim.open },
    { label: 'Überfällig', icon: CalendarDays, amount: claim.overdue },
  ];

  return <div className="crm-stack payment-workspace">
    <Panel titleId="account-heading" title={'Zahlungsstand · ' + account.invoiceNumber} icon={Wallet} focusOnOpen
      caption={data.terms.subject + ' · ' + data.terms.route.party.name + ' · Stichtag ' + date(today)}
      actions={<Tag tone={!active ? 'success' : status === 'overdue' ? 'danger' : 'neutral'}>{paymentStates[status]}</Tag>}>
      <div className="record-tools">
        <button className="craft-link" disabled={busy} onClick={close}><ArrowLeft size={16} aria-hidden="true" />Zum Beleg</button>
        <button className="craft-action" disabled={busy} onClick={() => void run(async () =>
          update(await api<FileState>(path + '/files/' + data.id)), 'Zahlungsstand aktualisiert.')}>
          <RefreshCw size={16} aria-hidden="true" />Zahlungsstand aktualisieren</button>
      </div>
      <div className="payment-metrics" aria-live="polite">
        {metrics.map(({ label, icon: Icon, amount }) =>
          <div key={label}><Icon size={18} aria-hidden="true" /><span>{label}</span><strong>{eur(amount)}</strong></div>)}
      </div>
      {active && <div className="payment-target" data-status={status}>
        <strong>{eur(claim.payNow)} {discount?.available ? 'mit Skonto' : status === 'overdue' ? 'überfällig' :
          plan?.instalments ? 'nächste Rate' : 'zu zahlen'}</strong>
        <span>{discount?.available ? 'Skontofrist bis ' + date(discount.until) + ' · ' : ''}Fälligkeit {date(claim.dueOn)}</span>
      </div>}
      {discount && <span>
        {percentLabel(discount.basisPoints)} von {eur(discount.basis)} · {eur(discount.amount)} Skonto
        {' '}bis {date(discount.until)} · {claim.discountApplied !== '0.00' ?
          'angerechnet' : discount.available ? 'bei vollständiger Zahlung' : 'nicht mehr verfügbar'}
      </span>}
      {plan?.instalments && <ol className="payment-rates">
        {claim.rates.map(row => <li key={row.number}>
          <div className="org-unit">
            <small>Rate {row.number} · {date(row.dueOn)}</small><strong>{eur(row.amount)}</strong>
          </div>
          <div className="org-unit">
            <small>Angerechnet {eur(row.paid)}</small>
            {row.open === '0.00' ? <span className="payment-paid"><CheckCircle2 size={16} aria-hidden="true" /> Bezahlt</span> :
              <strong>{eur(row.open)} {row.dueOn < today ? 'überfällig' : 'offen'}</strong>}
          </div>
        </li>)}
      </ol>}
    </Panel>
    <div key={account.digest} className="invoice-split payment-actions">
      <PaymentTools controls={actions} />
      <CollectionTools controls={actions} />
    </div>
    <CollectionHistory view={account} />
  </div>;
}
