import { useState } from 'react';
import { BadgeEuro, FileText } from 'lucide-react';
import { decimal } from './prices';
import { date, field, when } from './sales';
import { Panel } from './design';
import { covers, money, type AgreementControls, type Balance, type Deed, type Retention } from './contracts';

export type SecurityProps = AgreementControls & { balance: Balance; currency: string; pending: boolean };
const forms = { hold: 'Einbehalt', receipt: 'Zahlungseingang', guarantee: 'Bürgschaft' };
type Kind = keyof typeof forms;

export function RecordSecurity({ balance, data, currency, save, busy }: SecurityProps) {
  const [kind, select] = useState<Kind>();
  const types: Kind[] = ['hold', 'receipt'];
  if (data.rights.deeds) types.push('guarantee');
  return <Panel titleId="new-security" title="Nachweis erfassen" icon={BadgeEuro}
    caption="Dokumentieren Sie eine Vereinbarung oder einen tatsächlichen Geldeingang. Hier wird keine Überweisung ausgelöst.">
    <div className="org-actions" role="group" aria-label="Art des Nachweises">
      {types.map(k => <button key={k} className="craft-action" aria-pressed={kind === k}
        disabled={busy} onClick={() => select(k)}>{forms[k]} erfassen</button>)}
    </div>
    {kind && <form className="crm-stack" key={kind} autoComplete="off" onSubmit={event => {
      event.preventDefault();
      const values = new FormData(event.currentTarget);
      const amount = decimal(field(values, 'amount'));
      const dates = { from: field(values, 'from'), until: field(values, 'until') };
      const reference = field(values, 'reference');
      const payload = kind === 'guarantee' ? { ...dates, amount, issuer: field(values, 'issuer'),
        certificate: field(values, 'certificate'), custody: field(values, 'custody'), wording: String(values.get('wording')) }
        : kind === 'hold' ? { ...dates, amount, reference } : { amount, reference, on: field(values, 'on') };
      save({ [kind]: payload }, forms[kind] + ' erfasst.', () => select(undefined));
    }}>
      <div className="crm-fields">
        <label>Betrag in {currency}<input name="amount" required inputMode="decimal" maxLength={18} pattern="[0-9]{1,15}([.,][0-9]{1,2})?" /></label>
        {kind === 'receipt' ?
          <label>Eingangsdatum<input name="on" type="date" required max={balance.today} defaultValue={balance.today} /></label>
          : <>
            <label>Gültig ab<input name="from" type="date" required max={kind === 'hold' ? balance.today : '9999-12-31'} defaultValue={balance.today} /></label>
            <label>Gültig bis<input name="until" type="date" required max="9999-12-31" /></label>
          </>}
      </div>
      {kind === 'guarantee' ? <>
        <div className="crm-fields">
          <label>Bürge<input name="issuer" required maxLength={160} /></label>
          <label>Urkundennummer<input name="certificate" required maxLength={160} /></label>
          <label>Verwahrort des Originals<input name="custody" required maxLength={320} /></label>
        </div>
        <label>Wortlaut der Urkunde<textarea name="wording" rows={5} required maxLength={16000} /></label>
        <p>Die Abschrift bleibt zugriffsbeschränkt. Die Freigabe eines Einbehalts erfolgt gesondert.</p>
      </> : <label>{kind === 'hold' ? 'Sicherungsabrede' : 'Zahlungsbeleg'}<input name="reference" required maxLength={160} /></label>}
      <label className="quote-check"><input type="checkbox" required />Ich habe die Angaben am Original geprüft.</label>
      <div className="org-actions">
        <button className="craft-action primary" disabled={busy}>{forms[kind]} speichern</button>
        <button className="craft-link" type="button" disabled={busy} onClick={() => select(undefined)}>Abbrechen</button>
      </div>
    </form>}
  </Panel>;
}

export function DeedCopy({ deed, close }: { deed: Deed; close: () => void }) {
  return <Panel titleId="contract-deed" title={'Urkunde ' + deed.certificate} icon={FileText} focusOnOpen
    caption={deed.issuer + ' · ' + money(deed.amount, deed.currency)}
    actions={<button className="craft-action" onClick={close}>Abschrift schließen</button>}>
    <p>{date(deed.from)} bis {date(deed.until)} · Original in {deed.custody}</p>
    <p className="sales-text">{deed.wording}</p>
    <details><summary>Herkunft der Abschrift</summary><div className="org-unit">
      <small>Erfasst am {when(deed.recordedAt)} · Konto {deed.recordedBy}</small>
      <small>Prüfsumme (SHA-256)</small><code>{deed.digest}</code>
    </div></details>
  </Panel>;
}

export function ReleaseForm({ hold, balance, actor, data, currency, busy, save, review, deed }: SecurityProps & {
  hold: Retention; review: (id: string) => void; deed?: Pick<Deed, 'guaranteeId' | 'issuer' | 'certificate'>;
}) {
  const [selection, select] = useState('');
  const expiry = hold.until <= balance.today;
  const available = balance.guarantees.filter(g => data.rights.deeds && g.recordedBy !== actor && covers(g, hold, balance.today));
  if (hold.agreement.actorId === actor) return <p>Eine andere Person muss diesen Einbehalt prüfen.</p>;
  if (!expiry && !available.length) return <p>Vor dem {date(hold.until)} ist eine passende, unabhängig erfasste Bürgschaft erforderlich.</p>;
  const substitution = available.find(g => g.id === selection);
  const ready = selection === 'expired' && expiry || substitution && deed?.guaranteeId === substitution.id;
  return <form className="crm-stack" autoComplete="off" onSubmit={event => {
    event.preventDefault();
    if (ready) save({ release: { holdId: hold.id, guaranteeId: substitution?.id ?? null,
      reference: field(new FormData(event.currentTarget), 'reference') } }, 'Einbehalt freigegeben. Zahlung noch offen.');
  }}>
    <label>Grund der Freigabe<select required value={selection} onChange={event => select(event.target.value)}>
      <option value="">Bitte auswählen</option>
      {expiry && <option value="expired">Frist erreicht</option>}
      {available.map(g => <option value={g.id} key={g.id}>Bürgschaft {balance.guarantees.indexOf(g) + 1} · {money(g.amount, currency)}</option>)}
    </select></label>
    {substitution && <div className="org-unit">
      <p>{money(substitution.amount, currency)} · {date(substitution.from)} bis {date(substitution.until)}</p>
      <button className="craft-action" type="button" disabled={busy} onClick={() => review(substitution.id)}>Urkunde prüfen</button>
      {ready && deed && <p>{deed.issuer} · {deed.certificate}</p>}
    </div>}
    <label>Freigabevermerk<input name="reference" required maxLength={160} /></label>
    <label className="quote-check" key={selection}><input type="checkbox" required disabled={!ready} />
      {substitution ? 'Ich habe Urkunde, Deckung und Laufzeit geprüft.' : 'Ich habe Frist und Freigabe geprüft.'}
    </label>
    <div><button className="craft-action primary" disabled={busy || !ready}>Einbehalt freigeben</button></div>
  </form>;
}

export function PayoutForm({ hold, balance, busy, save, actor }: SecurityProps & { hold: Retention }) {
  if (!hold.release) return null;
  if (hold.release.actorId === actor) return <p>Eine andere Person muss die Auszahlung dokumentieren.</p>;
  return <form className="crm-stack" autoComplete="off" onSubmit={event => {
    event.preventDefault();
    const values = new FormData(event.currentTarget);
    save({ payout: { holdId: hold.id, on: field(values, 'on'), reference: field(values, 'reference') } },
      'Eingang des freigegebenen Betrags dokumentiert.');
  }}>
    <label>Auszahlungsdatum<input name="on" type="date" min={hold.release.recordedAt.slice(0, 10)} max={balance.today}
      defaultValue={balance.today} required /></label>
    <label>Auszahlungsbeleg<input name="reference" required maxLength={160} /></label>
    <label className="quote-check"><input type="checkbox" required />Der Betrag ist vollständig eingegangen.</label>
    <div><button className="craft-action primary" disabled={busy}>Auszahlung dokumentieren</button></div>
  </form>;
}
