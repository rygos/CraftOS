import type { ReceivedInvoice } from './electronic';
import { netChange } from './prices';

export const causes = {
  document: 'Prüfen Sie die Rechnungsart. Abschläge, Bezugsrechnungen und geplante Lieferungen brauchen eine eigene Prüfung.',
  order: 'Die Bestellnummer gehört zu keiner Bestellung dieser Gesellschaft. Prüfen Sie den Bestellbezug.',
  supplier: 'Name oder Anschrift weichen von der Bestellung ab. Klären Sie den Absender mit dem Lieferanten.',
  state: 'Prüfen Sie den Versandstatus und das Bestelldatum.',
  article: 'Der Artikel fehlt in der Bestellung. Prüfen Sie die Artikelnummer und die Bezeichnung.',
  ambiguous: 'Mehrere Positionen kommen infrage. Fordern Sie eine eindeutige Zuordnung an.',
  unit: 'Die Einheiten stimmen nicht überein. Klären Sie die Mengeneinheit.',
  price: 'Preisabweichung. Prüfen Sie Preisbasis und Rabatt mit dem Lieferanten.',
  quantity: 'Die berechnete Menge überschreitet die noch offene Bestellmenge.',
  receipt: 'Nicht genügend Ware anrechenbar. Prüfen Sie die Eingänge, Buchungen und Reklamationen.',
  plan: 'Der Materialplan hat sich geändert. Prüfen Sie den Bedarf im Projekt.',
  closed: 'Das Projekt ist abgeschlossen. Klären Sie die Kosten mit der Projektleitung.',
  package: 'Legen Sie im Projekt ein Arbeitspaket mit Auftragsbezug an.',
};
type Problem = keyof typeof causes;
type Target = { packageId: string; title: string; orderNumber: string };
export type MatchLine = {
  bill: Omit<ReceivedInvoice['lines'][number], 'category' | 'rate'>;
  problem: Problem | null; position: number | null; article: string | null; unit: string | null;
  ordered: string | null; available: string | null; invoiced: string | null; expectedNet: string | null;
  deliveries: { receiptId: string; slip: string; slipLine: number; quantity: string }[] | null;
  account: { project: { name: string; number: string }; target: Target | null; options: Target[] | null;
    recorded: boolean; approved: boolean } | null;
};
export type Comparison = {
  incomingId: string; digest: string; invoice: string; seller: string; orderNumber: string; net: string;
  orderId: string | null; revision: number | null; problem: Problem | null; lines: MatchLine[];
  matchedAt: string | null; receiptKey: string | null; canConfirm: boolean;
};

export function comparisonState(data: Comparison) {
  if (data.problem || data.lines.some(line => line.problem)) return 'blocked';
  if (!data.matchedAt) return 'ready';
  if (data.lines.some(line => line.account && !line.account.recorded)) return 'pending';
  return 'complete';
}

export function priceDifference(expected: string, actual: string) {
  return expected === actual ? 'Preis prüfen' : netChange(expected, actual) + ' EUR';
}
