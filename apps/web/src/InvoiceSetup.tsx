import { CalendarRange, Settings2 } from 'lucide-react';
import { address, applicable, latestRevision, type BillingControls, type Rule } from './billing';
import { EmptyState, Panel, Tag } from './design';
import { date, field, when } from './sales';

export function InvoiceSetup({ page, company, busy, api, index, path, run, saved }: BillingControls & { saved: () => Promise<void> }) {
  const { rules } = page;
  const current = applicable(rules, index.today);
  const reference = current ?? rules.at(-1);
  const party = reference?.seller;

  return <div className="invoice-split">
    {index.rights.configure && <Panel icon={Settings2} titleId="rule-edit" title={rules.length ? 'Neue Regelversion' : 'Rechnungsregel anlegen'}
      focusOnOpen caption="Die Gesellschaft gibt den Namen vor. Prüfen Sie die übrigen Angaben anhand Ihrer Unterlagen.">
      <form className="crm-stack" autoComplete="off" onSubmit={event => {
        event.preventDefault();
        const form = new FormData(event.currentTarget);
        const input = {
          revision: latestRevision(rules), version: field(form, 'version'), effective: field(form, 'effective'),
          street: field(form, 'street'), postalCode: field(form, 'postalCode'), city: field(form, 'city'),
          vatId: field(form, 'vatId'), contact: field(form, 'contact'), email: field(form, 'email'), phone: field(form, 'phone'),
          iban: field(form, 'iban'), taxBasisPoints: Number(field(form, 'rate')), paymentDays: Number(field(form, 'days')),
          approvalRequired: form.has('approval'), autoDispatch: form.has('dispatch'),
          evidence: field(form, 'evidence'), confirmed: form.has('confirmed'),
        };
        void run(async () => {
          await api<Rule>(path + '/rules', 'POST', input);
          await saved();
        }, 'Rechnungsregel gespeichert.', 'Bitte deutsche Anschrift, USt-IdNr., Telefonnummer und IBAN mit Prüfziffer prüfen.');
      }}>
        <div className="invoice-fields">
          <label>Bezeichnung der Regel<input name="version" maxLength={60} required /></label>
          <label>Gültig ab<input name="effective" type="date" min="2000-01-01" max="2199-12-31" required defaultValue={index.today} /></label>
        </div>
        <fieldset className="crm-stack">
          <legend>Absender · {company.name}</legend>
          <label>Straße und Hausnummer<input name="street" maxLength={160} required defaultValue={party?.address.street} /></label>
          <div className="invoice-fields">
            <label>Postleitzahl<input inputMode="numeric" name="postalCode" pattern="[0-9]{5}" required
              maxLength={5} defaultValue={party?.address.postalCode} /></label>
            <label>Ort in Deutschland<input name="city" required maxLength={100} defaultValue={party?.address.city} /></label>
            <label>USt-IdNr.<input name="vatId" maxLength={11} pattern="[Dd][Ee][0-9]{9}" required
              placeholder="DE und neun Ziffern" defaultValue={party?.vatId} /></label>
            <label>Kontaktperson<input name="contact" required maxLength={100} defaultValue={party?.contact} /></label>
            <label>Telefon<input name="phone" type="tel" required maxLength={48} defaultValue={party?.phone} /></label>
            <label>E-Mail des Absenders<input name="email" type="email" required maxLength={254} defaultValue={party?.email} /></label>
          </div>
          <label>Deutsche IBAN<input name="iban" maxLength={32} required defaultValue={party?.iban} /></label>
        </fieldset>
        <fieldset className="crm-stack">
          <legend>Zahlung und Freigabe</legend>
          <div className="invoice-fields">
            <label>Umsatzsteuer<select name="rate" required defaultValue={reference?.taxBasisPoints ?? ''}>
              <option value="">Satz auswählen</option><option value="1900">19 %</option><option value="700">7 %</option>
            </select></label>
            <label>Zahlungsziel in Tagen<input name="days" type="number" min={1} max={365} defaultValue={reference?.paymentDays ?? 14} required /></label>
          </div>
          <label className="quote-check"><input type="checkbox" name="approval" defaultChecked={reference?.approvalRequired ?? true} />
            Einzelrechnungen vor der Ausstellung freigeben lassen</label>
          <label className="quote-check"><input type="checkbox" name="dispatch" defaultChecked={reference?.autoDispatch ?? true} />
            Nach der Ausstellung automatisch ins lokale Testpostfach zustellen</label>
          <small>Abrechnungspläne brauchen immer eine unabhängige Freigabe. Der Satz gilt für alle Positionen eines Belegs.</small>
        </fieldset>
        <label>Prüfvermerk<input name="evidence" required maxLength={300} /></label>
        <label className="quote-check"><input type="checkbox" name="confirmed" required />
          Ich habe Absender, Kontodaten und Geltung für die betroffenen Leistungen geprüft.</label>
        <button className="craft-action primary" disabled={busy}>Regel speichern</button>
      </form>
    </Panel>}
    <Panel titleId="rule-versions" icon={CalendarRange} title="Regelverlauf" focusOnOpen={!index.rights.configure}
      caption="Maßgeblich ist das Leistungsdatum. Bei gleichem Beginn gilt die zuletzt gespeicherte Fassung.">
      {!rules.length && <EmptyState>Noch keine Regel für diese Gesellschaft.</EmptyState>}
      {rules.map(rule => <details key={rule.revision} open={current === rule}>
        <summary>{rule.version} · ab {date(rule.effective)} {rule === current && <Tag tone="success">Heute gültig</Tag>}</summary>
        <div className="org-unit">
          <strong>{rule.seller.name}</strong>
          <span>{address(rule.seller.address)}</span>
          <span>{rule.seller.vatId} · {rule.seller.iban}</span>
          <span>{rule.seller.contact} · {rule.seller.phone} · {rule.seller.email}</span>
          <span>{rule.taxBasisPoints / 100} % Umsatzsteuer · {rule.paymentDays} Tage</span>
          <span>{rule.approvalRequired ? 'Freigabe erforderlich' : 'Direkte Ausstellung möglich'}</span>
          <span>{rule.autoDispatch ? 'Automatische' : 'Manuelle'} Testzustellung</span>
          <span>{rule.evidence}</span>
          <small>Fassung {rule.revision} · {when(rule.verifiedAt)} · Konto {rule.verifiedBy}</small>
        </div>
      </details>)}
      <small>Ein Regelwechsel wirkt auf künftige Ausstellungen und offene Fälligkeiten. Ausgestellte Belege bleiben unverändert.</small>
    </Panel>
  </div>;
}
