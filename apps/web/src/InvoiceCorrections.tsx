import { useState } from 'react';
import { FileCheck2, History, RotateCcw } from 'lucide-react';
import { applicable, eur, type BillingControls, type FileState } from './billing';
import { correctionNames, previewCorrection } from './corrections';
import { Panel, Tag } from './design';
import { date, field } from './sales';

type Props = BillingControls & { data: FileState; update: (file: FileState) => void };

export function DocumentChain({ data }: { data: FileState }) {
  const account = data.corrections;
  if (!account || (account.entries.length === 1 && !data.terms.correction)) return null;
  return <Panel titleId="bill-chain" title="Belegkette" icon={History}
    focusOnOpen={data.status === 'cancelled' || data.status === 'issued'}
    caption="Ausgestellte Belege in zeitlicher Reihenfolge"
    actions={<div className="billing-amount"><small>Belegsaldo</small><strong>{eur(account.gross)}</strong></div>}>
    <ol className="bill-chain" aria-label="Belegkette und Saldo">
      {account.entries.map((entry, index) => {
        const active = account.activeId === entry.invoiceId;
        return <li key={entry.invoiceId} className={active ? 'current' : undefined}>
          <div className="record-tools">
            <strong>{index + 1}. {correctionNames[entry.kind]}</strong>
            <Tag tone={active ? 'success' : 'neutral'}>{active ? 'Gültig' : entry.kind === 'cancellation' ? 'Gegenbeleg' : 'Storniert'}</Tag>
          </div>
          <div className="org-unit">
            <strong>{entry.number}</strong><small>{date(entry.issuedOn)}</small>
            {entry.sourceNumber && <small>Zu {entry.sourceNumber}</small>}
          </div>
          <div className="org-unit">
            <div className="bill-line"><small>Netto</small><span>{eur(entry.net)}</span></div>
            <div className="bill-line"><small>Umsatzsteuer</small><span>{eur(entry.tax)}</span></div>
            <div className="bill-line"><span>Brutto</span><strong>{eur(entry.gross)}</strong></div>
          </div>
          <div className="bill-line bill-total"><span>Saldo</span><strong>{eur(entry.runningGross)}</strong></div>
        </li>;
      })}
    </ol>
    <small>Der Belegsaldo enthält nur ausgestellte Rechnungen und Gegenbelege. Zahlungen werden getrennt erfasst.</small>
  </Panel>;
}

export function CorrectionForm({ data, busy, api, index, page, run, path, update }: Props) {
  const { terms, status } = data;
  const { rights } = index;
  const last = data.invoices[0];
  const lines = terms.correction?.lines ?? terms.order.lines;
  const [values, setValues] = useState(() => lines.map(line => line.net.replace('.', ',')));
  if (!data.corrections || !last || !rights.correct || !rights.edit) return null;
  const action = status === 'issued' ? 'cancel' : status === 'cancelled' ? 'replace' : 'withdraw';
  if (action === 'withdraw' && !terms.correction) return null;
  const replace = action === 'replace';
  const cancel = action === 'cancel';
  const title = cancel ? 'Storno vorbereiten' : replace ? 'Korrektur vorbereiten' : 'Entwurf zurückziehen';
  if (replace && terms.tax && !rights.assessTax)
    return <p>Für die Neuausstellung benötigst du zusätzlich das Recht zur Steuerprüfung.</p>;
  if (replace && applicable(page.rules, terms.serviceDate)?.revision !== terms.rule.revision)
    return <p>Die damalige Steuerregel hat sich geändert. Eine Neuausstellung mit den alten Werten ist gesperrt.</p>;
  const preview = replace ? previewCorrection(terms, values) : null;
  const Icon = replace ? FileCheck2 : RotateCcw;
  return <details className="correction-form">
    <summary><Icon size={16} aria-hidden="true" />{title}</summary>
    <form className="crm-stack" onSubmit={event => {
      event.preventDefault();
      if (replace && !preview?.changed) return;
      const form = new FormData(event.currentTarget);
      void run(async () => update(await api<FileState>(path + '/files/' + data.id + '/correction', 'POST', {
        revision: data.revision, digest: data.digest, invoiceId: last.document.id, invoiceDigest: last.digest,
        action, reason: field(form, 'reason'), confirmed: form.has('confirmed'), netAmounts: preview?.netAmounts,
      })), cancel ? 'Stornoentwurf angelegt.' : replace ? 'Korrekturentwurf angelegt.' : 'Entwurf zurückgezogen.');
    }}>
      <div className="tax-note">
        <strong>{last.document.number} · {date(last.document.issuedOn)}</strong>
        <span>{cancel ? 'Der Stornoentwurf ändert den Saldo noch nicht. Erst die Ausstellung hebt die Forderung auf.' :
          replace ? 'Ändere die Nettobeträge der betroffenen Positionen. Auftrag, Mengen und Steuersätze bleiben erhalten.' :
          'Der Entwurf bleibt im Verlauf sichtbar. Der letzte ausgestellte Beleg bleibt gültig.'}</span>
      </div>
      {replace && <>
        {lines.map((line, i) => <label key={i}>
          {i + 1}. {line.name} · Netto in Euro
          <small>{line.quantity.replace('.', ',')} {line.unit} · bisher {eur(line.net)}</small>
          <input required inputMode="decimal" maxLength={20} autoComplete="off" disabled={busy}
            value={values[i]} onChange={event => {
              const next = event.target.value;
              setValues(previous => previous.map((entry, k) => k === i ? next : entry));
            }} />
        </label>)}
        <div className="tax-preview" role="status">
          {!preview ? 'Bitte positive Beträge mit maximal zwei Nachkommastellen eingeben.' :
            !preview.changed ? 'Ändere mindestens einen Positionsbetrag.' : <>
              <span>Netto {eur(preview.totals.net)} · Steuer {eur(preview.totals.tax)}</span>
              <strong>Neuer Rechnungsbetrag {eur(preview.totals.gross)}</strong>
            </>}
        </div>
      </>}
      <label>Interner Grund<input name="reason" maxLength={300} pattern=".*\S.*" required disabled={busy} /></label>
      <label className="quote-check"><input key={JSON.stringify(values)} name="confirmed" type="checkbox" required disabled={busy} />
        {cancel ? 'Ich habe den zu stornierenden Beleg geprüft.' : replace ?
          'Ich habe die korrigierten Beträge und die Steuerzuordnung überprüft.' :
          'Ich möchte diese Fassung zurückziehen.'}</label>
      <button className="craft-action" disabled={busy || (replace && !preview?.changed)}>
        {cancel ? 'Stornoentwurf anlegen' : replace ? 'Korrekturentwurf anlegen' : 'Zurückziehen bestätigen'}</button>
    </form>
  </details>;
}
