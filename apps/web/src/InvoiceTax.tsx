import { useState } from 'react';
import { BadgeCheck } from 'lucide-react';
import { eur, type Order, type Route, type DraftRule, type Terms } from './billing';
import { choiceFor, costLabels, reverse, taxModes, type Choice, type Classification,
  type Cost, type Split, type TaxDraft, type TaxMode } from './invoiceTax';
import { date, when } from './sales';

type TaxProps = {
  choice: Choice | null; saved?: TaxDraft; select: (next: Choice | null) => void; rule: DraftRule;
  order: Order; route: Route; day: string; single: boolean; busy: boolean;
};

export function TaxFields({ choice, saved, select, rule, order, route, day, single, busy }: TaxProps) {
  const count = single ? order.lines.length : 1;
  const mode = choice?.mode;
  const [changed, setChanged] = useState(0);
  const proof = saved?.mode === mode ? saved?.reverse : null;
  const direct = route.kind === 'b2b' && route.party.recipientId === order.customerId;
  const consumer = route.kind === 'b2c';
  const showRows = single && choice && (consumer || mode === 'regular');
  const change = (position: number, patch: Partial<Classification>) => {
    if (choice) select({ ...choice, lines: choice.lines.map(row => row.position === position ? { ...row, ...patch } : row) });
  };
  return <fieldset className="crm-stack tax-fields" disabled={busy}>
    <legend>Steuern und Kosten</legend>
    {rule.policy?.regime === 'small' ? <strong>{taxModes.small}</strong> :
      <label>Steuerfall
        <select value={mode ?? ''} onChange={event => {
          const value = event.target.value as TaxMode | '';
          select(value ? choiceFor(value, rule, count) : null);
        }}>
          <option value="">Standardsatz · {rule.taxBasisPoints / 100} %</option>
          {single && <option value="regular">{consumer ? 'Steuer und Lohn' : taxModes.regular}</option>}
          <option value="exempt">{taxModes.exempt}</option>
          {direct && <><option value="construction">{taxModes.construction}</option>
            <option value="cleaning">{taxModes.cleaning}</option></>}
        </select>
      </label>}
    {!choice && <small>{single ? (consumer ? 'Wählen Sie „Steuer und Lohn“, um Arbeitslohn von Material zu trennen.' :
      'Für einen Mischsatz die Positionen einzeln zuordnen.') : 'Im offenen Abschnitt muss das Steuerverfahren gleich bleiben.'}</small>}
    {choice && <div className="crm-stack" key={choice.mode}>
      <div className="crm-stack" onChange={() => setChanged(n => n + 1)}>
        {choice.mode === 'exempt' && <>
          <label>Grundlage der Befreiung auf der Rechnung
            <input name="exemption" required maxLength={180} defaultValue={saved?.exemption ?? ''} placeholder="§ 4 Nr. … UStG" />
          </label>
          <small>Geben Sie die zutreffende Nummer aus § 4 UStG an. Der Beleg nennt „Steuerbefreit gemäß“ und Ihre Angabe. Für § 19 und § 13b gelten eigene Verfahren.</small>
        </>}
        {choice.mode === 'small' && <small>Steuerbefreiung für Kleinunternehmer nach § 19 UStG. Auf dem Beleg wird keine Umsatzsteuer ausgewiesen.</small>}
        {reverse(choice.mode) && <>
          <strong>Steuerschuldnerschaft des Leistungsempfängers</strong>
          <small>Für {choice.mode === 'construction' ? 'Bauleistungen, ohne reine Planung oder Überwachung' : 'Gebäudereinigung'}.
            Prüfen Sie die zum Leistungstag gültige Bescheinigung USt 1 TG für {route.party.name}.</small>
          <label>USt-IdNr. des Empfängers<input name="buyerVatId" required maxLength={11} pattern="[Dd][Ee][0-9]{9}"
            placeholder="DE und neun Ziffern" defaultValue={proof?.vatId} /></label>
          <label>Interne Referenz der Bescheinigung<input name="certificate" required maxLength={100} defaultValue={proof?.certificate} /></label>
          <div className="invoice-fields">
            <label>Bescheinigung ab<input type="date" name="proofFrom" required min="2000-01-01" max={day}
              defaultValue={proof?.from} /></label>
            <label>Bescheinigung bis<input type="date" name="proofThrough" required min={day} max="2199-12-31"
              defaultValue={proof?.through} /></label>
          </div>
          <label className="quote-check"><input type="checkbox" name="recipientChecked" required />
            Leistungsart, Empfänger und Voraussetzungen für die Steuerschuld nach § 13b UStG geprüft.</label>
        </>}
        {showRows && <>
          {consumer && <small>Nur ausdrücklich markierte Arbeitskosten erscheinen im Ausweis nach § 35a EStG.
            Gemischte Positionen müssen im Vertrag getrennt sein. Eine persönliche Steuerermäßigung wird hier nicht berechnet.</small>}
          {choice.lines.map(({ position, basisPoints, cost }) => {
            const line = order.lines[position - 1];
            return <div key={position} className="tax-line">
              <div><strong>{position}. {line.name}</strong><small>{eur(line.net)} netto</small></div>
              <div className="tax-options">
                {choice.mode === 'regular' && <label>USt. Position {position}
                  <select value={basisPoints} onChange={event => change(position, { basisPoints: Number(event.target.value) })}>
                    <option value={1900}>19 %</option><option value={700}>7 %</option>
                  </select>
                </label>}
                {consumer && <label>Kostenart Position {position}
                  <select value={cost} onChange={event => change(position, { cost: event.target.value as Cost })}>
                    <option value="other">{costLabels.other}</option><option value="labor">{costLabels.labor}</option>
                    <option value="material">{costLabels.material}</option>
                  </select>
                </label>}
              </div>
            </div>;
          })}
        </>}
        <label>Interne Begründung der Steuerprüfung
          <textarea name="taxReason" rows={2} required maxLength={300} defaultValue={saved?.mode === mode ? saved?.reason : ''} />
        </label>
      </div>
      <label className="quote-check" key={changed}><input type="checkbox" name="taxConfirmed" required />
        Ich habe Steuerfall, Positionen und erforderliche Nachweise geprüft.</label>
    </div>}
  </fieldset>;
}

export function TaxBreakdown({ split }: { split: Split }) {
  const { groups, labor, selection } = split;
  return <>
    {groups.map(group => group.category === 'S' ? <div key={group.rate} className="bill-line">
      <span>{group.rate} % USt. auf {eur(group.net)}</span><span>{eur(group.tax)}</span>
    </div> : <div key={group.category} className="tax-note">
      <strong>{group.legalText ?? taxModes[selection.mode]}</strong>
      {!group.legalText && <small>Kein gesonderter Steuerausweis</small>}
    </div>)}
    {labor && <div className="tax-note">
      <strong>Enthaltene Arbeitskosten · § 35a EStG</strong>
      <span>Positionen {labor.positions.join(', ')}{selection.mode === 'regular' && <> · {eur(labor.net)} netto + {eur(labor.tax)} USt.</>}</span>
      <strong>{eur(labor.gross)} im Rechnungsbetrag</strong>
      <small>Die persönliche steuerliche Begünstigung ist gesondert zu prüfen.</small>
    </div>}
  </>;
}

export function TaxReview({ terms }: { terms: Terms }) {
  const { rule, tax } = terms;
  if (!rule.policy) return null;
  const proof = tax?.selection.reverse;
  return <details>
    <summary>{tax ? 'Steuerprüfung' : 'Steuerregel'} · Stand {rule.revision}</summary>
    <div className="org-unit">
      <strong>{rule.version} · {date(rule.effective)} bis {date(rule.policy.through)}</strong>
      <span>{rule.policy.source}</span>
      {tax && <>
        <div className="invoice-company"><BadgeCheck size={16} aria-hidden="true" />{taxModes[tax.selection.mode]}</div>
        <span>{tax.selection.reason}</span>
        {proof && <>
          <span>{proof.vatId} · Bescheinigung {proof.certificate}</span>
          <span>Gültig vom {date(proof.from)} bis {date(proof.through)}</span>
        </>}
        <small>{when(tax.checkedAt)} · Konto {tax.checkedBy}</small>
      </>}
      <small>Interne Nachweise bleiben im Vorgang.</small>
    </div>
  </details>;
}
