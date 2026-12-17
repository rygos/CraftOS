import { useState, type ReactNode } from 'react';
import { BadgeEuro, CalendarClock, QrCode } from 'lucide-react';
import { eur, type BillingControls, type FileState } from './billing';
import { Panel, Tag } from './design';
import { PaymentPlanFields } from './PaymentPlanFields';
import { canRemind, editPlan, methods, previewPlan, reminderSteps, type PaymentView, type TransferSlip } from './payments';
import { normalizedAmount } from './progressBilling';
import { date, field } from './sales';

export type AccountControls = Pick<BillingControls, 'api' | 'busy' | 'index' | 'run'> & {
  url: string; account: PaymentView; file: FileState; update: (view: PaymentView) => void;
};

type FormProps = {
  controls: AccountControls; action: string; submit: string; success: string; confirm: string;
  children?: ReactNode; disabled?: boolean; reason?: boolean; revision?: number;
  values?: (form: FormData) => object; invalid?: string;
};

function ConfirmForm({ controls, action, submit, success, confirm, children, disabled, reason, values, invalid, revision }: FormProps) {
  const { url, account, busy, api, update, run } = controls;
  const [stamp, changed] = useState(0);
  return <form className="crm-stack payment-form" autoComplete="off" onChange={event => {
    if (!(event.target instanceof HTMLInputElement && event.target.name === 'confirmed')) changed(n => n + 1);
  }} onSubmit={event => {
    event.preventDefault();
    if (busy || disabled) return;
    const form = new FormData(event.currentTarget);
    const input = values?.(form) ?? {};
    const confirmed = form.has('confirmed');
    void run(async () => {
      if (action === 'test-reply') {
        const reply = await api<object>(url + '/test-reply', 'POST', { ...input, confirmed, intentId: account.intent?.id });
        update(await api<PaymentView>(url + '/confirm', 'POST', reply));
      } else {
        update(await api<PaymentView>(url, 'POST', { ...input, action, confirmed, requestId: crypto.randomUUID(),
          revision: account.revision, digest: account.digest, reason: reason ? field(form, 'reason') : undefined }));
      }
    }, success, invalid ?? 'Bitte die Angaben und den aktuellen Zahlungsstand prüfen.');
  }}>
    {children}
    {reason && <label>Interner Grund<input name="reason" maxLength={300} required disabled={busy} pattern=".*\S.*" /></label>}
    <label key={String(stamp) + '-' + revision} className="quote-check">
      <input type="checkbox" name="confirmed" required disabled={busy || disabled} />{confirm}
    </label>
    <button className="craft-action primary" disabled={busy || disabled}>{submit}</button>
  </form>;
}

function BankReceipt({ controls }: { controls: AccountControls }) {
  const { busy, account: { today, claim }, file } = controls;
  const [raw, setRaw] = useState(claim.payNow.replace('.', ','));
  const paid = normalizedAmount(raw);
  const [day, choose] = useState(today);
  const offer = claim.discount;
  const saving = offer && paid === offer.discounted && day <= offer.until && claim.paid === '0.00' ? offer.amount : null;
  const excess = paid && BigInt(paid.replace('.', '')) > BigInt(claim.open.replace('.', ''));
  return <ConfirmForm controls={controls} action="collect" submit="Zahlung erfassen" success="Zahlung erfasst."
    values={form => ({ amount: paid, reference: field(form, 'reference'), paidOn: day })}
    disabled={!paid || Boolean(excess)} confirm="Ich habe den Zahlungseingang auf dem Testkonto geprüft.">
    <div className="invoice-fields">
      <label>Eingang in Euro<input maxLength={20} required inputMode="decimal" value={raw}
        disabled={busy} onChange={event => setRaw(event.target.value)} /></label>
      <label>Zahlungstag<input type="date" min={file.invoices[0].document.issuedOn} max={today} value={day}
        required disabled={busy} onChange={event => choose(event.target.value)} /></label>
    </div>
    <label>Bankreferenz<input name="reference" required maxLength={80} pattern={'[a-zA-Z0-9][a-zA-Z0-9._\\/\\-]*'}
      placeholder="z. B. BANK-264" disabled={busy} /></label>
    <small role="status">{!paid ? 'Bitte einen positiven Betrag mit höchstens zwei Nachkommastellen eingeben.' :
      excess ? 'Der Betrag übersteigt den offenen Rest.' : saving ? eur(saving) + ' Skonto werden angerechnet.' :
      'Teilbeträge reduzieren zuerst die älteste offene Rate. Jede Referenz darf nur einmal vergeben werden.'}</small>
  </ConfirmForm>;
}

function Agreement({ controls }: { controls: AccountControls }) {
  const { account: { claim, plan }, busy, file: { terms: { rule } } } = controls;
  const [terms, set] = useState(() => editPlan(claim.gross, rule.paymentDays, plan));
  const result = previewPlan(terms, claim.gross, rule.paymentDays);
  const [revision, reset] = useState(0);
  return <ConfirmForm controls={controls} revision={revision} action="terms" submit="Vereinbarung speichern" reason
    confirm="Ich habe die neue Vereinbarung mit dem Empfänger abgestimmt." disabled={Boolean(result.error)}
    values={() => ({ plan: result.plan ?? { mode: 'standard' } })} success="Neue Zahlungsvereinbarung protokolliert.">
    <small>Das Original bleibt unverändert. Fristen gelten ab Ausstellung. Änderungen sind nur vor der ersten Zahlung oder Erinnerung möglich.</small>
    <PaymentPlanFields value={terms} setValue={set} gross={claim.gross} days={rule.paymentDays}
      busy={busy} onEdit={() => reset(n => n + 1)} />
  </ConfirmForm>;
}

function Transfer({ controls }: { controls: AccountControls }) {
  const [slip, show] = useState<TransferSlip>();
  const { api, url, busy, run, account } = controls;
  const errors = {
    iban: 'Die hinterlegte IBAN ist ungültig. Bitte die freigegebenen Absenderdaten prüfen.',
    amount: 'Der Zahlbetrag liegt außerhalb des unterstützten Bereichs.',
    fields: 'Empfänger oder Verwendungszweck lassen sich nicht als Überweisungs-QR darstellen.',
  };
  return <div className="crm-stack">
    <small>Der Code enthält den aktuellen Zahlbetrag und die Kontoverbindung des ausgestellten Belegs.</small>
    <button className="craft-action" disabled={busy} onClick={() => void run(async () =>
      show(await api<TransferSlip>(url + '/qr')), 'Überweisungsdaten abgerufen.')}>
      <QrCode size={16} aria-hidden="true" />{slip ? 'QR-Code aktualisieren' : 'QR-Code anzeigen'}
    </button>
    {slip && (slip.error ? <p role="alert">{errors[slip.error]}</p> :
      slip.amount !== account.claim.payNow || slip.reference !== account.invoiceNumber ?
        <p role="alert">Der Zahlungsstand hat sich geändert. Bitte den Vorgang aktualisieren.</p> :
        <div className="payment-qr">
          {slip.png && <img alt="Überweisungs-QR mit den angezeigten Testdaten" src={'data:image/png;base64,' + slip.png} />}
          <div className="org-unit">
            <small>Empfänger</small><strong>{slip.name}</strong>
            <small>IBAN</small><span>{slip.iban}</span>
            <small>Verwendungszweck</small><span>{slip.reference}</span>
            <strong>{eur(slip.amount)}</strong>
          </div>
        </div>)}
    <Tag tone="warning">Testdaten · Keine Überweisung auslösen</Tag>
  </div>;
}

export function PaymentTools({ controls }: { controls: AccountControls }) {
  const { busy, account: state, index: { rights } } = controls;
  const allowed = state.testMode && rights.connectPayments && rights.recordPayments;
  const [method, select] = useState(rights.recordPayments ? 'bank' : 'qr');
  const pending = state.intent;
  const change = rights.managePayments && !state.history.some(e => e.kind === 'receipt' || e.kind === 'remind');
  const simulate = allowed && rights.simulatePayments;
  return <Panel titleId="account-income" title="Zahlung" icon={BadgeEuro}>
    {!state.active ? <div className="payment-preview"><strong>Forderung ausgeglichen</strong>
      <span>Der vollständige Verlauf bleibt einsehbar.</span></div> : pending ? <>
        <div className="tax-note">
          <strong>{methods[pending.channel!]} · {eur(pending.amount!)}</strong>
          <span>Die Bestätigung steht noch aus. Weitere Zahlungswege und Mahnungen sind bis zur Rückmeldung gesperrt.</span>
        </div>
        {simulate && <ConfirmForm controls={controls} action="test-reply" submit="Testrückmeldung prüfen"
          confirm="Rückmeldung für diesen Testvorgang übernehmen." success="Testrückmeldung verarbeitet."
          values={form => ({ status: field(form, 'status') })}>
          <label>Antwort des Testanbieters<select name="status" disabled={busy} defaultValue="pending">
            <option value="pending">Ausstehend</option><option value="confirmed">Bestätigt</option>
            <option value="declined">Abgelehnt</option>
          </select></label>
        </ConfirmForm>}
      </> : <>
        <label>Zahlungsweg<select value={method} onChange={event => select(event.target.value)} disabled={busy}>
          {rights.recordPayments && <option value="bank">Überweisung erfassen</option>}
          <option value="qr">Überweisungs-QR</option>
          {allowed && <><option value="online">Onlinezahlung · Test</option><option value="till">Kasse · Test</option></>}
          {change && <option value="terms">Vereinbarung ändern</option>}
        </select></label>
        {method === 'bank' ? <BankReceipt controls={controls} /> : method === 'terms' ? <Agreement controls={controls} /> :
          method === 'qr' ? <Transfer controls={controls} /> :
          <ConfirmForm key={method} controls={controls} action="connect" submit="Testzahlung anfragen"
            confirm="Ich habe Rechnung und Betrag geprüft." success="Testzahlung wartet auf Bestätigung."
            values={() => ({ amount: state.claim.payNow, channel: method })}>
            <div className="tax-note"><strong>{state.invoiceNumber} · {eur(state.claim.payNow)}</strong>
              <span>Nur Testbetrieb. Es fließt kein Geld. Keine Karten- oder Zugangsdaten eingeben.</span>
            </div>
          </ConfirmForm>}
      </>}
  </Panel>;
}

function ScheduleForm({ controls }: { controls: AccountControls }) {
  const { busy, account: state } = controls;
  const [values, set] = useState(() => (state.schedule ?
    [state.schedule.reminderAfter, state.schedule.firstAfter, state.schedule.secondAfter] : [3, 10, 21]).map(String));
  const [reminderAfter, firstAfter, secondAfter] = values.map(Number);
  const valid = 0 < reminderAfter && reminderAfter < firstAfter && firstAfter < secondAfter && secondAfter <= 365;
  return <ConfirmForm controls={controls} action="schedule" reason submit="Mahnfristen speichern"
    disabled={!valid} values={() => ({ schedule: { reminderAfter, firstAfter, secondAfter } })}
    confirm="Ich habe die Fristen für diesen Vorgang geprüft." success="Mahnfristen gespeichert.">
    <small>Kalendertage ab der jeweiligen Fälligkeit. Jede Stufe muss später liegen als die vorherige.</small>
    <div className="payment-deadlines">
      {['Erinnerung', '1. Mahnung', '2. Mahnung'].map((name, i) => <label key={name}>{name}
        <input type="number" min={1} max={365} value={values[i]} required disabled={busy} onChange={event => {
          const value = event.target.value;
          set(previous => previous.map((entry, k) => k === i ? value : entry));
        }} /></label>)}
    </div>
    {!valid && <small role="status">Bitte drei aufsteigende Fristen zwischen 1 und 365 Tagen eingeben.</small>}
  </ConfirmForm>;
}

export function CollectionTools({ controls }: { controls: AccountControls }) {
  const { busy, index: { rights }, file, account: state } = controls;
  const route = file.terms.route;
  const available = canRemind(state);
  const schedule = state.schedule;
  return <Panel titleId="account-reminders" title="Mahnwesen" icon={CalendarClock}
    actions={<Tag tone={!state.active ? 'success' : state.suspended ? 'warning' : 'neutral'}>
      {!state.active ? 'Beendet' : state.suspended ? 'Mahnsperre' : !schedule ? 'Ohne Fristen' : 'Manuelle Zustellung'}
    </Tag>}>
    {!state.active ? <span>Für die bezahlte Rechnung sind keine weiteren Mahnungen möglich.</span> : <>
      {schedule && <>
        <ol className="payment-steps">
          {[schedule.reminderAfter, schedule.firstAfter, schedule.secondAfter].map((days, i) =>
            <li key={i} className={state.nextStage === i + 1 ? 'current' : ''}>
              <small>{i === 0 ? 'Erinnerung' : i + '. Mahnung'}</small><strong>+ {days} {days === 1 ? 'Tag' : 'Tage'}</strong>
            </li>)}
        </ol>
        <div className="org-unit">
          <strong>{reminderSteps[state.nextStage]}{state.nextDate && ' ab ' + date(state.nextDate)}</strong>
          <span>{state.suspended ? 'Der Versand ist bis zur Freigabe gesperrt.' : state.intent ?
            'Bitte zuerst die ausstehende Zahlung klären.' : available ?
            'Überfälliger Restbetrag · ' + eur(state.claim.overdue) :
            state.nextStage ? 'Noch keine Zustellung fällig.' : 'Alle Stufen für diese Fälligkeit sind durchlaufen.'}</span>
        </div>
        {available && rights.sendReminders &&
          <ConfirmForm controls={controls} action="remind" submit={reminderSteps[state.nextStage] + ' zustellen'}
            confirm="Betrag, Empfänger und Fälligkeit sind geprüft." success="Im lokalen Testpostfach zugestellt.">
            <small>{route.party.name} · {route.kind === 'b2g' ? route.buyerReference : route.email}</small>
          </ConfirmForm>}
      </>}
      {!schedule && <span>Für diese Rechnung sind noch keine Mahnfristen vereinbart.</span>}
      {rights.manageReminders && <>
        {!state.intent && <details className="payment-details">
          <summary>{schedule ? 'Mahnfristen ändern' : 'Mahnfristen festlegen'}</summary>
          <ScheduleForm controls={controls} />
        </details>}
        <details className="payment-details">
          <summary>{state.suspended ? 'Mahnsperre aufheben' : 'Mahnsperre setzen'}</summary>
          <ConfirmForm controls={controls} action={state.suspended ? 'release' : 'hold'} reason
            submit={state.suspended ? 'Mahnversand freigeben' : 'Mahnversand sperren'}
            success={state.suspended ? 'Sperre aufgehoben.' : 'Sperre gesetzt.'}
            confirm={state.suspended ? 'Der Sperrgrund ist entfallen.' : 'Keine weiteren Mahnungen zulassen.'} />
        </details>
      </>}
      {state.testMode && rights.simulatePayments && !state.intent &&
        <details className="payment-details">
          <summary>Testdatum vorsetzen</summary>
          <ConfirmForm controls={controls} action="simulate" reason submit="Testdatum übernehmen"
            values={form => ({ testDate: field(form, 'testDate') })}
            confirm="Das Datum dieser Testrechnung nur vorwärts setzen." success="Testdatum übernommen.">
            <small>Nur für diese Rechnung, bis 1.095 Tage nach Ausstellung. Keine automatische Zustellung.</small>
            <label>Neuer Testtag<input type="date" disabled={busy} name="testDate" required min={state.today}
              defaultValue={state.nextDate && state.nextDate > state.today ? state.nextDate : ''} /></label>
          </ConfirmForm>
        </details>}
      <small>Nur Testpostfach. Keine automatische Feststellung von Verzug, keine Gebühren oder Zinsen.</small>
    </>}
  </Panel>;
}
