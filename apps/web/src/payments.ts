import { normalizedAmount } from './progressBilling';

export type PaymentPlan = {
  mode: 'discount' | 'instalments';
  discountDays?: number | null;
  discountBasisPoints?: number | null;
  instalments?: { days: number; amount: string }[] | null;
};
export const paymentModes = { standard: 'Zahlungsziel der Gesellschaft', discount: 'Skonto', instalments: 'Ratenzahlung' };
export type PlanFields = {
  mode: keyof typeof paymentModes;
  percent: string;
  duration: string;
  portions: { days: string; amount: string }[];
};
export type Schedule = { reminderAfter: number; firstAfter: number; secondAfter: number };
export const paymentStates = {
  open: 'Offen', partial: 'Teilbezahlt', overdue: 'Überfällig', paid: 'Bezahlt',
  cancelled: 'Storniert', correction: 'In Korrektur',
};
export type PaymentSummary = {
  status: keyof typeof paymentStates; open: string; dueOn: string;
  suspended: boolean; pending: boolean; reminderDue: boolean;
};
export const methods = { bank: 'Überweisung', online: 'Onlinezahlung', till: 'Kasse' };
export const eventLabels = {
  terms: 'Vereinbarung geändert', receipt: 'Zahlung eingegangen', hold: 'Mahnsperre gesetzt', release: 'Mahnsperre aufgehoben',
  simulate: 'Testdatum geändert', intent: 'Zahlung angefragt', pending: 'Bestätigung steht aus', declined: 'Zahlung abgelehnt',
  schedule: 'Mahnfristen festgelegt', remind: 'Im Testpostfach zugestellt',
};
type PaymentEvent = {
  id: string; revision: number; kind: keyof typeof eventLabels; actorId: string; occurredAt: string; businessDate: string;
  reason: string | null; reference: string | null; paidOn: string | null; channel: keyof typeof methods | null;
  amount: string | null; discount: string | null; plan: PaymentPlan | null; schedule: Schedule | null;
  notice: { stage: number; subject: string; message: string; dueOn: string; receiptId: string; digest: string;
    destination: string; channel: string; amount: string } | null;
};
export type PaymentView = {
  invoiceId: string; invoiceNumber: string; revision: number; digest: string; today: string;
  status: keyof typeof paymentStates; active: boolean; suspended: boolean; plan: PaymentPlan | null;
  claim: {
    dueOn: string; gross: string; paid: string; discountApplied: string; open: string; payNow: string; overdue: string;
    discount: { until: string; basisPoints: number; basis: string; amount: string; discounted: string; available: boolean } | null;
    rates: { number: number; dueOn: string; amount: string; paid: string; open: string }[];
  };
  schedule: Schedule | null; nextStage: number; nextDate: string | null;
  intent: PaymentEvent | null; testMode: boolean; history: PaymentEvent[];
};
export type TransferSlip = {
  name: string; iban: string; reference: string; amount: string; error: 'iban' | 'amount' | 'fields' | null; png: string | null;
};
export const reminderSteps = ['Keine weitere Stufe', 'Zahlungserinnerung', 'Erste Mahnung', 'Zweite Mahnung'];
export const percentLabel = (points: number) => (points / 100).toLocaleString('de-DE', { maximumFractionDigits: 2 }) + ' %';
const cents = (amount: string) => BigInt(amount.replace('.', ''));
const eurString = (n: bigint) => n / 100n + '.' + String(n % 100n).padStart(2, '0');

export function divideAmount(gross: string, count: number) {
  if (!Number.isInteger(count) || count < 2 || count > 24) return [];
  const total = cents(gross);
  const piece = total / BigInt(count);
  return Array.from({ length: count }, (_, i) => ({
    days: String((i + 1) * 30),
    amount: eurString(i === count - 1 ? total - piece * BigInt(i) : piece).replace('.', ','),
  }));
}

export function editPlan(gross: string, days: number, plan?: PaymentPlan | null): PlanFields {
  return {
    mode: plan?.mode ?? 'standard', percent: String((plan?.discountBasisPoints ?? 200) / 100).replace('.', ','),
    duration: String(plan?.discountDays ?? Math.min(10, days)),
    portions: plan?.instalments?.map(r => ({ days: String(r.days), amount: r.amount.replace('.', ',') })) ??
      divideAmount(gross, 3),
  };
}

export function previewPlan(fields: PlanFields, gross: string, paymentDays: number): {
  error?: string; plan?: PaymentPlan; saving?: string; payNow?: string;
} {
  const basis = cents(gross);
  if (fields.mode === 'standard') return {};
  if (fields.mode === 'discount') {
    const days = Number(fields.duration);
    const pct = normalizedAmount(fields.percent);
    if (!Number.isInteger(days) || days < 1 || days > paymentDays)
      return { error: 'Die Skontofrist muss zwischen einem Tag und dem Zahlungsziel liegen.' };
    if (!pct || cents(pct) >= 10000n) return { error: 'Bitte 0,01 bis 99,99 Prozent eingeben.' };
    const saving = (basis * cents(pct) + 5000n) / 10000n;
    if (saving <= 0n || saving >= basis) return { error: 'Skonto und Restbetrag müssen mindestens einen Cent betragen.' };
    return { plan: { mode: 'discount', discountDays: days, discountBasisPoints: Number(cents(pct)) },
      saving: eurString(saving), payNow: eurString(basis - saving) };
  }
  const instalments: { days: number; amount: string }[] = [];
  let total = 0n;
  for (const entry of fields.portions) {
    const amount = normalizedAmount(entry.amount);
    const days = Number(entry.days);
    if (!amount || !Number.isInteger(days) || days <= (instalments.at(-1)?.days ?? 0) || days > 730)
      return { error: 'Bitte positive Beträge und aufsteigende Fristen bis 730 Tage eintragen.' };
    instalments.push({ amount, days });
    total += cents(amount);
  }
  if (instalments.length < 2 || instalments.length > 24 || total !== basis)
    return { error: 'Die Summe von 2 bis 24 Raten muss genau dem Rechnungsbetrag entsprechen.' };
  return { plan: { mode: 'instalments', instalments }, payNow: instalments[0].amount };
}

export const canRemind = (data: PaymentView) => data.active && !data.suspended && !data.intent &&
  Boolean(data.nextDate && data.nextDate <= data.today && data.claim.overdue !== '0.00');
