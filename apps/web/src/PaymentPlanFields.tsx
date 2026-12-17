import { Calculator } from 'lucide-react';
import { eur } from './billing';
import { divideAmount, paymentModes, percentLabel, previewPlan, type PaymentPlan, type PlanFields } from './payments';

type Props = {
  value: PlanFields; setValue: (fields: PlanFields) => void; busy: boolean;
  gross: string; days: number; onEdit?: () => void;
};

export function PaymentPlanFields({ value, setValue, gross, days, busy, onEdit }: Props) {
  const preview = previewPlan(value, gross, days);
  const change = (patch: Partial<PlanFields>) => {
    setValue({ ...value, ...patch });
    onEdit?.();
  };
  return <div className="payment-fields">
    <label>Zahlungsvereinbarung
      <select value={value.mode} disabled={busy} onChange={event => change({ mode: event.target.value as PlanFields['mode'] })}>
        {Object.entries(paymentModes).map(([key, title]) => <option value={key} key={key}>{title}</option>)}
      </select>
    </label>
    {value.mode === 'discount' && <>
      <div className="invoice-fields">
        <label>Skonto in Prozent<input required inputMode="decimal" maxLength={5} value={value.percent}
          disabled={busy} onChange={event => change({ percent: event.target.value })} /></label>
        <label>Skontofrist in Tagen<input required type="number" min={1} max={days} value={value.duration}
          disabled={busy} onChange={event => change({ duration: event.target.value })} /></label>
      </div>
      <small>Ab Ausstellung für eine vollständige Zahlung innerhalb der Frist. Grundlage sind {eur(gross)}.</small>
    </>}
    {value.mode === 'instalments' && <>
      <div className="invoice-fields">
        <label>Anzahl der Raten<select value={value.portions.length} disabled={busy}
          onChange={event => change({ portions: divideAmount(gross, Number(event.target.value)) })}>
          {Array.from({ length: 23 }, (_, i) => <option key={i} value={i + 2}>{i + 2}</option>)}
        </select></label>
        <button type="button" className="craft-action" disabled={busy}
          onClick={() => change({ portions: divideAmount(gross, value.portions.length) })}>
          <Calculator size={16} aria-hidden="true" />Gleichmäßig aufteilen</button>
      </div>
      <small>Fristen ab Ausstellung. Eine neue Aufteilung ersetzt alle Raten und legt den Rundungsrest auf die letzte Rate.</small>
      {value.portions.map((part, i) => {
        const update = (patch: Partial<typeof part>) =>
          change({ portions: value.portions.map((entry, k) => k === i ? { ...entry, ...patch } : entry) });
        return <div key={i} className="payment-rate-fields">
          <label>Rate {i + 1} in Euro<input required inputMode="decimal" maxLength={20} disabled={busy}
            value={part.amount} onChange={event => update({ amount: event.target.value })} /></label>
          <label>Rate {i + 1} nach Tagen<input required type="number" min={1} max={730} disabled={busy}
            value={part.days} onChange={event => update({ days: event.target.value })} /></label>
        </div>;
      })}
    </>}
    {value.mode !== 'standard' && <div className="payment-preview" role="status">
      {preview.error ? <strong>{preview.error}</strong> : preview.payNow &&
        <strong>{preview.saving ? eur(preview.saving) + ' Skonto · Zahlbetrag ' : 'Erste Rate '}{eur(preview.payNow)}</strong>}
    </div>}
  </div>;
}

export function TermsNote({ plan }: { plan?: PaymentPlan | null }) {
  if (!plan) return null;
  return <div className="tax-note">
    {plan.mode === 'discount' ? <strong>{percentLabel(plan.discountBasisPoints!)} Skonto bei vollständiger Zahlung
      innerhalb von {plan.discountDays} {plan.discountDays === 1 ? 'Tag' : 'Tagen'} ab Ausstellung</strong> : <>
      <strong>Vereinbarte Raten ab Ausstellung</strong>
      {plan.instalments?.map((row, i) => <span key={i}>Rate {i + 1} · {eur(row.amount)} nach {row.days} Tagen</span>)}
    </>}
  </div>;
}
