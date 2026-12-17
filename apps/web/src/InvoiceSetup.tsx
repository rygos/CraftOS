import { useState } from 'react';
import { rateLabel, type TaxWindow } from './invoiceTax';
import { CalendarRange, Settings2 } from 'lucide-react';
import { address, applicable, latestRevision, type BillingControls, type Rule } from './billing';
import { EmptyState, Panel, Tag } from './design';
import { date, field, when } from './sales';

export function InvoiceSetup({ page, company, busy, api, index, path, run, saved }: BillingControls & { saved: () => Promise<void> }) {
  const { rules } = page;
  const current = applicable(rules, index.today);
  const reference = current ?? rules.at(-1);
  const party = reference?.seller;
  const bounded = rules.some(row => row.policy);
  const [dated, setDated] = useState(index.rights.publishTaxRules && (bounded || !rules.length));
  const [effective, setEffective] = useState(index.today);
  const [through, setThrough] = useState('');
  const [correction, setCorrection] = useState(0);
  const [regime, setRegime] = useState<TaxWindow['regime']>(reference?.policy?.regime ?? 'regular');
  const replaced = new Set(rules.map(row => row.policy?.replacesRevision));
  const active = rules.filter(row => row.policy && !replaced.has(row.revision));
  const amend = active.find(row => row.revision === correction);
  const start = amend?.effective ?? effective;
  const small = dated && regime === 'small';
  const canWrite = index.rights.configure && (!bounded || index.rights.publishTaxRules);
  const problem = !dated || amend || !through || !start ? null :
    through < start ? 'Das Enddatum liegt vor dem Beginn.' :
    active.some(row => row.effective <= through && row.policy!.through >= start)
      ? 'Für diesen Zeitraum besteht schon eine Regel. Wählen Sie eine Berichtigung oder ändern Sie die Daten.' :
    rules.some(row => !row.policy && row.effective > start)
      ? 'Der Zeitraum muss nach den bisherigen unbefristeten Einstellungen beginnen.' : null;

  return <div className="invoice-split">
    {canWrite && <Panel icon={Settings2} titleId="rule-edit" title={rules.length ? 'Neue Regelversion' : 'Rechnungsregel anlegen'}
      focusOnOpen caption="Die Gesellschaft gibt den Namen vor. Prüfen Sie die übrigen Angaben anhand Ihrer Unterlagen.">
      <form className="crm-stack" autoComplete="off" onSubmit={event => {
        event.preventDefault();
        const form = new FormData(event.currentTarget);
        if (problem) return;
        const input = {
          policy: dated ? { through: field(form, 'through'), regime, source: field(form, 'source'),
            requireOrderReference: form.has('requireOrderReference'), replacesRevision: correction || null } : null,
          revision: latestRevision(rules), version: field(form, 'version'), effective: field(form, 'effective'),
          street: field(form, 'street'), postalCode: field(form, 'postalCode'), city: field(form, 'city'),
          vatId: field(form, 'vatId'), contact: field(form, 'contact'), email: field(form, 'email'), phone: field(form, 'phone'),
          iban: field(form, 'iban'), taxBasisPoints: small ? 0 : Number(field(form, 'rate')), paymentDays: Number(field(form, 'days')),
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
          <label>Gültig ab<input name="effective" type="date" min="2000-01-01" max="2199-12-31" required
            value={start} readOnly={Boolean(amend)} onChange={event => setEffective(event.target.value)} /></label>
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
        {index.rights.publishTaxRules && <fieldset className="crm-stack">
          <legend>Steuerregeln</legend>
          {!bounded && <label className="quote-check"><input type="checkbox" checked={dated}
            onChange={event => setDated(event.target.checked)} />Regelzeitraum und Steuerverfahren festlegen</label>}
          {!dated ? <small>Für alle Positionen gilt derselbe Satz. Für Mischsätze, Befreiungen oder Arbeitskosten legen Sie einen Zeitraum fest.</small> : <>
            {active.length > 0 && <label>Zeitraum anlegen oder berichtigen
              <select value={correction} onChange={event => setCorrection(Number(event.target.value))}>
                <option value={0}>Neuer Zeitraum</option>
                {active.map(row => <option key={row.revision} value={row.revision}>
                  {row.version} · {date(row.effective)} bis {date(row.policy!.through)}
                </option>)}
              </select>
            </label>}
            <div className="invoice-fields">
              <label>Gültig bis einschließlich<input type="date" name="through" required min={start} max="2199-12-31"
                value={amend?.policy?.through ?? through} readOnly={Boolean(amend)}
                onChange={event => setThrough(event.target.value)} /></label>
              <label>Steuerverfahren<select value={regime} onChange={event => setRegime(event.target.value as TaxWindow['regime'])}>
                <option value="regular">Regelbesteuerung</option><option value="small">Kleinunternehmer · § 19</option>
              </select></label>
            </div>
            {amend && <strong>Berichtigung von Stand {amend.revision} · {amend.version} vom {date(amend.effective)} bis {date(amend.policy!.through)}. Prüfen Sie alle Angaben neu. Ausgestellte Rechnungen behalten ihre Fassung.</strong>}
            <label>Grundlage der Regel<input name="source" required maxLength={300} placeholder="Vorgabe und Stand" /></label>
            <label className="quote-check"><input name="requireOrderReference" type="checkbox"
              defaultChecked={reference?.policy?.requireOrderReference} />Bestellnummer bei Firmen und Behörden verlangen</label>
            <small>{small ? 'Alle Rechnungen brauchen die bestätigte Anwendung von § 19 UStG. Die Voraussetzungen prüft Ihr Betrieb.' :
              'Der Standardsatz lässt sich bei der Rechnung je Position ändern. Sonderfälle erfordern eine gesonderte Prüfung.'}</small>
            <small>Zeiträume dürfen sich nicht überschneiden. Nach Ablauf ist eine neue Regel erforderlich. Die Umstellung auf Zeiträume gilt dauerhaft für diese Gesellschaft.</small>
            {problem && <strong role="status">{problem}</strong>}
          </>}
        </fieldset>}
        <fieldset className="crm-stack">
          <legend>Zahlung und Freigabe</legend>
          <div className="invoice-fields">
            {!small && <label>Umsatzsteuer<select name="rate" required defaultValue={reference?.taxBasisPoints || ''}>
              <option value="">Satz auswählen</option><option value="1900">19 %</option><option value="700">7 %</option>
            </select></label>}
            <label>Zahlungsziel in Tagen<input name="days" type="number" min={1} max={365} defaultValue={reference?.paymentDays ?? 14} required /></label>
          </div>
          <label className="quote-check"><input type="checkbox" name="approval" defaultChecked={reference?.approvalRequired ?? true} />
            Einzelrechnungen vor der Ausstellung freigeben lassen</label>
          <label className="quote-check"><input type="checkbox" name="dispatch" defaultChecked={reference?.autoDispatch ?? true} />
            Nach der Ausstellung automatisch ins lokale Testpostfach zustellen</label>
          <small>Abrechnungspläne brauchen immer eine unabhängige Freigabe.</small>
        </fieldset>
        <label>Prüfvermerk<input name="evidence" required maxLength={300} /></label>
        <label className="quote-check" key={start + through + regime + dated + correction}><input type="checkbox" name="confirmed" required />
          Ich habe Absender, Kontodaten und Geltung für die betroffenen Leistungen geprüft.</label>
        <button className="craft-action primary" disabled={busy || Boolean(problem)}>Regel speichern</button>
      </form>
    </Panel>}
    <Panel titleId="rule-versions" icon={CalendarRange} title="Regelverlauf" focusOnOpen={!canWrite}
      caption="Für jede Leistung zählt die an diesem Tag gültige Regel.">
      {bounded && index.rights.configure && !canWrite &&
        <small>Für neue Fassungen benötigen Sie die Berechtigung zum Veröffentlichen von Steuerregeln.</small>}
      {!rules.length && <EmptyState>Noch keine Regel für diese Gesellschaft.</EmptyState>}
      {rules.map(rule => <details key={rule.revision} open={current === rule}>
        <summary>{rule.version} · ab {date(rule.effective)}{rule.policy && <> bis {date(rule.policy.through)}</>} {replaced.has(rule.revision) && <Tag>Berichtigt</Tag>} {rule === current && <Tag tone="success">Heute gültig</Tag>}</summary>
        <div className="org-unit">
          <strong>{rule.seller.name}</strong>
          <span>{address(rule.seller.address)}</span>
          <span>{rule.seller.vatId} · {rule.seller.iban}</span>
          <span>{rule.seller.contact} · {rule.seller.phone} · {rule.seller.email}</span>
          <span>{rateLabel(rule)} · {rule.paymentDays} Tage</span>
          {rule.policy && <>
            <span>Grundlage · {rule.policy.source}</span>
            <span>Bestellnummer für Firmen und Behörden {rule.policy.requireOrderReference ? 'erforderlich' : 'optional'}</span>
            {rule.policy.replacesRevision && <span>Berichtigt Fassung {rule.policy.replacesRevision}</span>}
          </>}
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
