import { paymentStates } from './payments';
import { CorrectionForm, DocumentChain } from './InvoiceCorrections';
import { correctionNames, documentAmounts, signed } from './corrections';
import { hybridProfile, profiles } from './electronic';
import { TaxReview } from './InvoiceTax';
import { nextTotals, taxModes } from './invoiceTax';
import { lazy, Suspense, useState } from 'react';
import { BadgeCheck, CalendarRange, Download, FileCheck2, History, MailCheck, RefreshCw, Send } from 'lucide-react';
import { actions, applicable, deliveryStatus, eur, interval, states, tone, type BillingControls,
  type Evidence, type FileState, type InvoiceAction } from './billing';
import { EmptyState, Panel, Tag } from './design';
import { saveFile } from './files';
import { BillAmounts, InvoiceSummary } from './InvoiceSummary';
import { PaymentPanel, PaymentStatus, StageSummary } from './InvoiceProgress';
import { hasStaleBalance, stageNames } from './progressBilling';
import { date, field, when } from './sales';

const InvoiceAccount = lazy(() => import('./InvoiceAccount'));

type Props = BillingControls & { data: FileState; update: (file: FileState) => void; edit: () => void };
const descriptions = {
  approve: 'Ich habe Empfänger, Beträge und die vorliegende Fassung geprüft.',
  reject: 'Ich sende diese Fassung mit meinem Vermerk zur Überarbeitung zurück.',
  submit: 'Ich reiche diese Fassung zur unabhängigen Prüfung ein.',
  pause: 'Während der Pause werden keine neuen Belege ausgestellt.',
  resume: 'Offene Fälligkeiten werden beim nächsten Lauf nachgeholt.',
  issue: 'Ich bestätige die verbindliche Ausstellung im lokalen Testsystem.',
  run: 'Ich bestätige die Ausstellung für alle fälligen Termine dieses Laufs.',
};
const labels = {
  submit: 'Zur Prüfung einreichen', approve: 'Freigabe erteilen', reject: 'Ablehnen',
  pause: 'Plan pausieren', resume: 'Plan fortsetzen', issue: 'Rechnung ausstellen', run: 'Fälligkeiten verarbeiten',
};

export function availableActions({ index: { today, rights }, data, actor }: Pick<Props, 'index' | 'data' | 'actor'>) {
  const { status, terms, approval, preparedBy, history, nextDate } = data;
  const plan = terms.months > 0;
  const buttons: InvoiceAction[] = [];
  if (hasStaleBalance(data)) return buttons;
  if (terms.correction && !rights.correct && status !== 'submitted') return buttons;
  if (status === 'draft' && rights.edit && (!plan || rights.plans)) buttons.push('submit');
  if (status === 'submitted' && rights.approve && preparedBy !== actor && history.at(-1)?.actorId !== actor)
    buttons.push('approve', 'reject');
  if ((status === 'approved' || (status === 'draft' && !plan && !terms.rule.approvalRequired)) &&
    rights.issue && actor !== approval?.actorId &&
    (plan ? rights.plans : terms.settlement?.kind === 'advance' ? terms.serviceDate >= today : terms.serviceDate <= today) &&
    (plan || !terms.rule.autoDispatch || rights.dispatch)) buttons.push('issue');
  if (status === 'active' && rights.process && rights.issue && actor !== approval?.actorId && nextDate && nextDate <= today)
    buttons.push('run');
  if (status === 'active' && rights.plans && nextDate) buttons.push('pause');
  if (status === 'paused' && rights.plans) buttons.push('resume');
  return buttons;
}

function ActionForm(props: Props & { payment: () => void }) {
  const { data, actor, index, busy, api, path, run, update, edit } = props;
  const { status, terms, nextDate, approval, history } = data;
  const [selected, setSelected] = useState<InvoiceAction>();
  const nextRule = nextDate ? applicable(props.page.rules, nextDate) : null;
  const next = nextRule && nextDate && nextTotals(terms, nextRule, nextDate);
  const credit = terms.correction?.kind === 'cancellation';
  const changedRule = !credit && !['issued', 'cancelled', 'active', 'paused'].includes(status) &&
    applicable(props.page.rules, terms.serviceDate)?.revision !== terms.rule.revision;
  const buttons = availableActions(props).filter(key => (!changedRule || key === 'reject') && (key !== 'run' || next));
  const action = buttons.find(value => value === selected) ?? buttons[0];
  const plan = terms.months > 0;
  const label = (key: InvoiceAction) => key !== 'issue' ? labels[key] : plan ? 'Plan aktivieren' :
    credit ? 'Storno ausstellen' : terms.correction ? 'Korrekturrechnung ausstellen' : labels[key];
  const following = status === 'issued' && terms.settlement && terms.settlement.kind !== 'final';
  const canEdit = !terms.correction && (!terms.plan || index.rights.managePayments) && index.rights.edit && (!terms.tax || index.rights.assessTax) && (following || !['issued', 'active'].includes(status)) && (!plan || index.rights.plans);
  const change = history.at(-1);
  const preparation = terms.correction && history.find(item => item.revision === terms.correction?.preparedRevision);
  return <Panel titleId="invoice-step" title={plan ? 'Abrechnungsplan' : 'Bearbeitungsstand'} icon={plan ? CalendarRange : BadgeCheck}
    actions={<button className="craft-action" disabled={busy} onClick={() => void run(async () =>
      update(await api<FileState>(path + '/files/' + data.id)), 'Vorgang geladen.')}>
      <RefreshCw size={16} aria-hidden="true" />Vorgang aktualisieren</button>}>
    <div className="record-tools">
      <Tag tone={tone(status)}>{status === 'active' && !nextDate ? 'Plan beendet' : states[status]}</Tag>
      {!plan && <div className="billing-amount"><small>{credit ? 'Stornobetrag' : terms.settlement ? status === 'issued' ? 'Zahlbetrag bei Ausgabe' : 'Zahlbetrag' : 'Bruttobetrag'}</small>
        <strong>{eur(signed(terms, terms.totals.payable))}</strong></div>}
      <small>Fassung {data.revision}</small>
    </div>
    {plan && <div className="org-unit">
      <strong>{interval(terms.months)} ab {date(terms.serviceDate)}</strong>
      <span>{terms.until ? 'Bis einschließlich ' + date(terms.until) : 'Ohne Enddatum'} · {index.timeZone}</span>
      {nextDate && <span>Nächste Fälligkeit · {date(nextDate)}</span>}
      {nextRule && next && <strong>{eur(next.gross)} · Regel {nextRule.version}</strong>}
      {nextDate && !next && <strong>Für diesen Termin fehlen eine passende Regel oder aktuelle Steuerangaben. Bitte vor dem Lauf prüfen.</strong>}
      <small>Je Termin zählt die dann gültige Regel. Der Lauf holt bis zu zwölf fällige Termine nach.</small>
    </div>}
    {preparation && <div className="tax-note">
      <strong>{credit ? 'Storno' : 'Korrektur'} · Interner Grund</strong>
      <span>{preparation.reason}</span><small>{when(preparation.occurredAt)} · Konto {preparation.actorId}</small>
    </div>}
    {change?.action === 'reject' && <p>Zur Überarbeitung · {change.reason}</p>}
    {approval && <div className="org-unit">
      <strong>Freigabe für Fassung {approval.revision}</strong>
      <span>{approval.reason}</span><small>{when(approval.occurredAt)} · Konto {approval.actorId}</small>
    </div>}
    {changedRule && <p role="status">Die Rechnungsregel hat sich geändert oder ist abgelaufen. Bitte den Entwurf neu prüfen.</p>}
    {hasStaleBalance(data) && <p role="status">Die Zahlungseingänge haben sich geändert. Bitte den Entwurf
      mit dem aktuellen Stand bearbeiten und neu prüfen.</p>}
    {status === 'submitted' && !changedRule && !hasStaleBalance(data) && !buttons.length && <p>Eine andere berechtigte Person prüft diese Fassung.</p>}
    {status === 'approved' && actor === approval?.actorId && <p>Freigabe und Ausstellung erfordern unterschiedliche Personen.</p>}
    {!plan && terms.settlement?.kind !== 'advance' && terms.serviceDate > index.today && <p>Ausstellung frühestens am {date(terms.serviceDate)}.</p>}
    {status !== 'issued' && terms.settlement?.kind === 'advance' && terms.serviceDate < index.today &&
      <p>Der geplante Leistungstag ist verstrichen. Bitte den Leistungsstand neu prüfen.</p>}
    {terms.rule.autoDispatch && !index.rights.dispatch && index.rights.issue &&
      <p>Für die automatische Zustellung benötigt die ausstellende Person auch das Versandrecht.</p>}
    {buttons.length > 1 && <div className="org-actions" role="group" aria-label="Nächster Schritt">
      {buttons.map(key => <button type="button" className="craft-action" key={key} disabled={busy}
        aria-pressed={action === key} onClick={() => { props.clear(); setSelected(key); }}>{label(key)}</button>)}
    </div>}
    {action && <form className="crm-stack" key={action} onSubmit={event => {
      event.preventDefault();
      const form = new FormData(event.currentTarget);
      const base = { revision: data.revision, digest: data.digest, confirmed: form.has('confirmed') };
      const trigger = action === 'run';
      void run(async () => update(await api<FileState>(path + '/files/' + data.id + (trigger ? '/run' : ''), 'POST',
        trigger ? base : { ...base, action, reason: field(form, 'reason') })),
      action === 'issue' && plan ? 'Abrechnungsplan aktiviert.' : actions[action] + '.');
    }}>
      {['approve', 'reject', 'pause', 'resume'].includes(action) &&
        <label>{action === 'reject' ? 'Ablehnungsgrund' : 'Vermerk'}<input name="reason" maxLength={300} required /></label>}
      <label className="quote-check"><input type="checkbox" name="confirmed" required />
        {action === 'issue' && plan ? 'Ich aktiviere diese Fassung als wiederkehrenden Abrechnungsplan.' : descriptions[action]}</label>
      <button className={'craft-action' + (action === 'reject' ? '' : ' primary')} disabled={busy}>
        {action === 'reject' ? 'Ablehnung speichern' : action === 'approve' ? 'Freigabe bestätigen' :
          buttons.length > 1 ? label(action) + ' bestätigen' : label(action)}</button>
    </form>}
    {data.account && <div className="org-unit">
      <strong>{paymentStates[data.account.status]} · Rest {eur(data.account.claim.open)}</strong>
      {data.account.active && <small>Fällig am {date(data.account.claim.dueOn)}{data.account.intent && ' · Bestätigung steht aus'}</small>}
      <button className="craft-action primary" disabled={busy} onClick={props.payment}>Zahlungen und Mahnwesen</button>
    </div>}
    {data.account && (data.account.intent || data.account.claim.paid !== '0.00') ?
      <small>Vor einem Storno muss die Zahlung geklärt werden.</small> : <CorrectionForm {...props} />}
    {canEdit && <button className={following ? 'craft-action primary' : 'craft-action'} type="button"
      disabled={busy} onClick={edit}>{following ? 'Folgerechnung erstellen' : 'Entwurf bearbeiten'}</button>}
  </Panel>;
}

function Output({ item, controls }: { item: Evidence; controls: Props }) {
  const { data, busy, file, path, run, api, update, index } = controls;
  const { document, receipt, attempts, digest } = item;
  const { totals, serviceDate, rule, route, correction } = document.terms;
  const credit = correction?.kind === 'cancellation';
  const reversed = data.corrections?.entries.some(entry => entry.kind === 'cancellation' && entry.sourceNumber === document.number);
  const endpoint = path + '/invoices/' + document.id;
  const last = attempts.at(-1)?.status;
  const format = item.format === 'ubl' ? 'XML' : 'PDF';
  const received = last === 'received';
  const download = (delivered: boolean) => void run(async () => {
    const blob = await file(endpoint + (delivered ? '/receipt' : '/original'));
    saveFile(blob, document.number + (delivered ? '-Empfang' : '') + '.' + format.toLowerCase());
  }, 'Belegdatei heruntergeladen.');
  return <article className="bill-output">
    <div className="record-tools">
      <h3>{correction && correctionNames[correction.kind] + ' · '}{document.terms.settlement && stageNames[document.terms.settlement.kind] + ' · '}{document.number}</h3>
      <Tag tone={received ? 'success' : 'warning'}>{last ? deliveryStatus[last] : 'Noch nicht zugestellt'}</Tag>
    </div>
    <div className="bill-context">
      <div><small>Ausgestellt</small><strong>{date(document.issuedOn)}</strong></div>
      <div><small>{document.terms.settlement?.kind === 'advance' ? 'Geplant für' : 'Leistung'}</small><strong>{date(serviceDate)}</strong></div>
      <div><small>Zahlbar bis</small><strong>{credit ? 'Entfällt' : reversed ? 'Storniert' : date(document.dueOn)}</strong></div>
      <div><small>{document.terms.settlement ? 'Zahlbetrag bei Ausgabe' : 'Bruttobetrag'}</small><strong>{eur(signed(document.terms, totals.payable))}</strong></div>
    </div>
    <div className="org-actions">
      <button type="button" disabled={busy} className="craft-action primary" onClick={() => download(false)}>
        <Download size={16} aria-hidden="true" />Original als {format}</button>
      {item.hybrid && <button type="button" className="craft-action" disabled={busy} onClick={() => void run(async () => {
        saveFile(await file(endpoint + '/zugferd'), document.number + '-ZUGFeRD.pdf');
      }, 'ZUGFeRD heruntergeladen.')}>
        <Download size={16} aria-hidden="true" />ZUGFeRD als PDF</button>}
      {receipt && <button className="craft-action" disabled={busy} onClick={() => download(true)}>
        <MailCheck size={16} aria-hidden="true" />Empfangskopie als {format}</button>}
    </div>
    {correction && <small>Zu {correction.source.number} vom {date(correction.source.issuedOn)}
      {correction.cancellation && ' · Nach Storno ' + correction.cancellation.number}</small>}
    {route.kind === 'b2b' && !correction && (!reversed || item.hybrid) && <div className="tax-note">
      <strong>{profiles[hybridProfile]}</strong>
      {item.hybrid ? <small>Ausfertigung vom {when(item.hybrid.generatedAt)} · Rechnungsdaten in factur-x.xml</small>
        : index.rights.createFormat ? <form className="crm-stack" onSubmit={event => {
          event.preventDefault();
          const confirmed = new FormData(event.currentTarget).has('confirmed');
          void run(async () => {
            await api(endpoint + '/formats', 'POST', { digest, confirmed, profile: hybridProfile });
            update(await api<FileState>(path + '/files/' + data.id));
          }, 'ZUGFeRD-PDF steht zum Download bereit.', 'Die Rechnung passt nicht zum unterstützten ZUGFeRD-Profil.');
        }}>
          <label className="quote-check"><input type="checkbox" required name="confirmed" />
            PDF mit denselben Rechnungsdaten zusätzlich zum XML-Original ablegen</label>
          <button disabled={busy} className="craft-action"><FileCheck2 size={16} aria-hidden="true" />ZUGFeRD erstellen</button>
        </form> : <small>Noch keine Ausfertigung erstellt.</small>}
      {document.terms.settlement?.kind === 'advance' && <small>Bei Anzahlungen kann das leere Lieferfeld einen
        Prüfhinweis auslösen. Der geplante Tag steht im Leistungszeitraum.</small>}
    </div>}
    <small>Testpostfach · {route.kind === 'b2g' ? route.buyerReference : route.email}</small>
    {receipt && <small>Eingegangen am {when(receipt.receivedAt)} · {receipt.destination}</small>}
    {last === 'route_changed' && <small>Die Empfängerprüfung passt nicht mehr zum Original. Die Zustellung ist gesperrt.</small>}
    {!received && (!reversed || receipt) && last !== 'route_changed' && index.rights.dispatch && <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      const confirmed = new FormData(event.currentTarget).has('confirmed');
      void run(async () => {
        await api<Evidence>(endpoint + '/dispatch', 'POST', { digest, confirmed });
        update(await api<FileState>(path + '/files/' + data.id));
      }, 'Zustellstatus aktualisiert.');
    }}>
      <label className="quote-check"><input type="checkbox" name="confirmed" required />
        Empfänger und Testkanal geprüft</label>
      <button className="craft-action" disabled={busy}><Send size={16} aria-hidden="true" />
        {last === 'receipt_pending' ? 'Bestätigung abrufen' : last ? 'Zustellung wiederholen' : 'Ins Testpostfach zustellen'}
      </button>
    </form>}
    <details>
      <summary>Belegstand und Versandverlauf</summary>
      <div className="org-unit">
        <strong>{document.terms.subject} · {route.party.name}</strong>
        <span>Regel {rule.version} · Stand {rule.revision} · {rule.seller.name}</span>
        <small>Ausgestellt am {when(document.issuedAt)} · Konto {document.issuedBy}</small>
        <small>Beleg aus Fassung {document.revision} {document.approval && ' · Freigabe für Fassung ' + document.approval.revision}</small>
        {document.terms.settlement ? <StageSummary terms={document.terms} /> :
          <BillAmounts {...documentAmounts(document.terms)} />}
        <TaxReview terms={document.terms} />
        <small>SHA-256 · Original</small><code>{digest}</code>
        {item.hybrid && <>
          <small>ZUGFeRD erstellt durch Konto {item.hybrid.generatedBy}</small>
          <small>SHA-256 · PDF</small><code>{item.hybrid.digest}</code>
          <small>SHA-256 · factur-x.xml</small><code>{item.hybrid.xmlDigest}</code>
        </>}
        {receipt && <>
          <small>Empfangsnummer {receipt.receiptId}</small>
          <small>{receipt.digest === digest ? 'Prüfwerte von Original und Empfangskopie stimmen überein.' : 'Prüfwerte weichen ab.'}</small>
        </>}
        {attempts.map(row => <span key={row.attempt}>{row.attempt}. {when(row.occurredAt)} · {deliveryStatus[row.status]}</span>)}
      </div>
    </details>
  </article>;
}

export function InvoiceFile(props: Props) {
  const { data } = props;
  const [payment, showPayment] = useState(false);
  if (payment && data.account) return <Suspense fallback={<p role="status">Zahlungsstand wird geladen …</p>}>
    <InvoiceAccount {...props} account={data.account} close={() => showPayment(false)} />
  </Suspense>;
  const plan = data.terms.months > 0;
  const showChain = data.corrections && data.corrections.entries.length > 1 &&
    (data.status === 'cancelled' || data.status === 'issued');
  return <div className="crm-stack">
    <DocumentChain data={data} />
    <div className="invoice-split">
      <InvoiceSummary titleId={'bill-' + data.revision} focus={!showChain} terms={data.terms} status={plan ? 'Plan bei Beginn' : states[data.status]} />
      <div className="crm-stack">
        <ActionForm key={data.revision} {...props} payment={() => showPayment(true)} />
        <PaymentStatus {...props} />
        <Panel titleId="invoice-history" title="Verlauf" icon={History}>
          <details>
            <summary>{data.history.length} {data.history.length === 1 ? 'Eintrag' : 'Einträge'} · jüngste zuerst</summary>
            {[...data.history].reverse().map(entry => <div className="org-unit" key={entry.revision}>
              <strong>{entry.revision}. {entry.action === 'issue' && plan ? 'Plan aktiviert' : actions[entry.action]}</strong>
              {entry.reason && <span>{entry.reason}</span>}
              {entry.tax && <>
                <span>Regelstand {entry.tax.ruleRevision} · {entry.tax.mode === 'default' ? 'Standardsatz' : taxModes[entry.tax.mode]} · {eur(entry.tax.gross)}</span>
                {entry.tax.reason && <span>{entry.tax.reason}</span>}
                {entry.tax.laborPositions.length > 0 && <span>Arbeitskosten in Position {entry.tax.laborPositions.join(', ')}</span>}
              </>}
              <small>{when(entry.occurredAt)} · Konto {entry.actorId}</small>
              <small>SHA-256 · Entwurf</small><code>{entry.digest}</code>
            </div>)}
          </details>
        </Panel>
      </div>
    </div>
    <PaymentPanel {...props} />
    {(data.invoices.length > 0 || data.status === 'active' || data.status === 'paused') &&
      <Panel titleId="billing-evidence" title="Ausgestellte Belege" icon={FileCheck2}
        caption="Original und Empfangskopie aus dem lokalen Testpostfach">
        {!data.invoices.length && <EmptyState>Für diesen Plan wurde noch kein Beleg ausgestellt.</EmptyState>}
        {data.invoices.map(item => <Output key={item.document.id + ':' + item.attempts.length} item={item} controls={props} />)}
      </Panel>}
  </div>;
}
