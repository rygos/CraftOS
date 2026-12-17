export const kinds = {
  material: 'Material', labor: 'Lohn', travel: 'Fahrt', subcontract: 'Fremdleistung', overhead: 'Fixe Gemeinkosten'
};
export const stateNames = {
  eligible: 'Mindestmarge erreicht', 'under-margin': 'Mindestmarge unterschritten', incomplete: 'Grundlagen fehlen',
  estimate: 'Unverbindlicher Kostenvoranschlag'
};
export const issueNames = {
  quantity: 'Menge fehlt', price: 'Preis fehlt', retired: 'Variante stillgelegt', basis: 'Währung oder Einheit abweichend'
};
export type Policy = {
  revision: number; currency: string; wage: string; rate: string; minimumBps: number; reason: string;
  actorId: string; occurredAt: string;
};
export type CostWorkspace = {
  rights: { read: boolean; calculate: boolean; configure: boolean; readEstimates: boolean; resolveStandard: boolean };
  policy: Policy | null;
};
export type CostItem = {
  kind: keyof typeof kinds; name: string; unit: string; quantity: string | null; priceUnit: string;
  amount: string | null; rate: string | null; bands: { from: string; amount: string }[] | null;
};
export type Standard = { assemblyId: string; editionId: string; quantity: string | null; rate: string | null };
export type Terms = { overheadBps: number; riskBps: number; profitBps: number; discountBps: number };
export type CostInput = {
  title: string; priceDate: string; policyRevision: number; terms: Terms; items: CostItem[] | null; standard: Standard | null;
};
export type CostSummary = {
  material: string; labor: string; travel: string; subcontract: string; fixedOverhead: string; overhead: string;
  costs: string; basis: string; risk: string; profit: string; beforeDiscount: string; discount: string;
  net: string; contribution: string; marginPercent: string;
};
export type RecordSummary = {
  id: string; title: string; priceDate: string; occurredAt: string; state: keyof typeof stateNames;
};
export type Calculation = {
  id: string; actorId: string; occurredAt: string; rule: string; state: keyof typeof stateNames;
  policy: Policy; input: CostInput; totals: CostSummary | null; standardReference: string | null;
  issues: { position: number; code: keyof typeof issueNames; name: string }[];
  lines: {
    kind: keyof typeof kinds; name: string; unit: string; quantity: string; priceUnit: string; amount: string;
    threshold: string | null; rate: string | null; cost: string; basis: string; net: string;
    source: { id: string; supplier: string; revision: number; validFrom: string } | null;
  }[];
};
export type Estimate = {
  id: string; title: string; notice: string; priceDate: string; currency: string; net: string; assumptions: string[];
  items: { name: string; unit: string; quantity: string; net: string }[];
};
export const percent = (bps: number) => String(bps / 100).replace('.', ',');
export function basisPoints(value: string) {
  const match = /^(\d{1,4})(?:[,.](\d{1,2}))?$/.exec(value.trim());
  if (!match) throw 400;
  return Number(match[1]) * 100 + Number((match[2] ?? '').padEnd(2, '0'));
}
