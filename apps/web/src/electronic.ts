import type { Address } from './billing';
import type { Page } from './catalog';

export const hybridProfile = 'zugferd-2.5.2-en16931';
export const formats = { ubl: 'XRechnung', zugferd: 'ZUGFeRD' };
export const profiles = { 'xrechnung-3.0.2-ubl': 'XRechnung 3.0.2 · UBL', [hybridProfile]: 'ZUGFeRD 2.5.2 · EN 16931' };
export const issues = {
  complete: 'Die eingelesenen Daten stimmen mit den unterstützten Regeln und der gewählten Gesellschaft überein.',
  receiver: 'Der Rechnungsempfänger stimmt nicht mit dem Namen der gewählten Gesellschaft überein.',
  duplicate: 'Für diese Umsatzsteuer-ID und Rechnungsnummer gibt es bereits einen geprüften Eingang.',
  required: 'Eine Pflichtangabe fehlt oder ist ungültig. Prüfen Sie auch die Kontaktdaten und den Bestellbezug.',
  profile: 'Format oder Profil wird nicht unterstützt. Bitte prüfen Sie Rechnungsart, Währung und Zahlungsweg.',
  tax: 'Steuerkategorie, Steuersatz oder Begründung passen nicht zusammen.',
  amount: 'Menge, Preis, Steuer oder Zahlbetrag sind nicht schlüssig. Prüfen Sie die Positionen und Summen.',
  structure: 'Die Datei enthält doppelte, zusätzliche oder nicht unterstützte Angaben.',
  syntax: 'Die XML-Daten sind unvollständig oder können nicht sicher eingelesen werden.',
  container: 'Das PDF enthält keine eindeutig lesbaren Rechnungsdaten im unterstützten ZUGFeRD-Profil.',
};

export type ElectronicFormat = { profile: typeof hybridProfile; digest: string; xmlDigest: string;
  generatedAt: string; generatedBy: string };
export type Check = { status: 'checked' | 'rejected'; reason: keyof typeof issues };
export type IncomingRow = Check & { id: string; format: keyof typeof formats; seller: string | null;
  number: string | null; payable: string | null; receivedAt: string; transferred: boolean };
export type Purchase = { id: string; incomingId: string; digest: string; orderReference: string; seller: string;
  number: string; issuedOn: string; gross: string; payable: string; transferredBy: string; transferredAt: string };
export type Inbox = Page<IncomingRow>;
export type Purchases = Page<Purchase> & { canCompare: boolean; matched: string[] | null };
export type ReceivedParty = { name: string; address: Address; email: string; vatId: string | null; code: string | null };
export type ReceivedInvoice = {
  number: string; type: '380' | '326'; issuedOn: string; dueOn: string; serviceDate: string; planned: boolean;
  note: string | null; seller: ReceivedParty; contact: string; phone: string; buyer: ReceivedParty;
  buyerReference: string; orderReference: string | null; salesOrder: string | null; iban: string; paymentReference: string; paymentTerms?: string;
  previous: { number: string; issuedOn: string }[];
  lines: { id: string; name: string; quantity: string; unit: string; basis: string; price: string;
    net: string; rate: string; category: string }[];
  groups: { category: string; rate: string; net: string; tax: string; legalText: string | null }[];
  net: string; tax: string; gross: string; prepaid: string; payable: string;
};
export type IncomingFile = { id: string; format: keyof typeof formats; size: number; digest: string;
  xmlDigest: string | null; rules: string; receivedBy: string; receivedAt: string; transfer: Purchase | null;
  inspection: Check & { profile: keyof typeof profiles | null; invoice: ReceivedInvoice | null } };

export function incomingFormat(file: Pick<File, 'name' | 'size'>) {
  const name = file.name.toLowerCase();
  if (file.size < 8) return;
  if (name.endsWith('.xml') && file.size <= 524288) return 'ubl';
  if (name.endsWith('.pdf') && file.size <= 4194304) return 'zugferd';
}

export function searchInbox(items: IncomingRow[], term: string, filter: string) {
  const text = term.trim().toLocaleLowerCase('de');
  return items.filter(row => (!filter || (filter === 'transferred' ? row.transferred : row.status === filter)) &&
    [row.number, row.seller, formats[row.format], issues[row.reason]].some(part => part?.toLocaleLowerCase('de').includes(text)));
}

export const fileName = (data: Pick<IncomingFile, 'id' | 'format'> & { inspection: Check }) =>
  'Eingang-' + data.id.replaceAll('-', '') +
  (data.inspection.status === 'rejected' ? '.bin' : data.format === 'ubl' ? '.xml' : '.pdf');

export const showRate = (category: string, rate: string) => category === 'AE' ? 'Empfänger schuldet Steuer'
  : category === 'E' ? 'Steuerfrei' : rate.replace('.', ',') + ' %';

const units: Record<string, string> = {
  C62: 'Stück', HUR: 'Std.', MIN: 'Min.', DAY: 'Tage', MON: 'Monate', MTR: 'm', MTK: 'm²', MTQ: 'm³',
  KMT: 'km', KGM: 'kg', TNE: 't', LTR: 'l', LS: 'pauschal', SET: 'Set',
};

export function describeQuantity(quantity: string, unit: string) {
  const name = unit === 'DAY' && Number(quantity) === 1 ? 'Tag' :
    unit === 'MON' && Number(quantity) === 1 ? 'Monat' : units[unit] ?? unit;
  return quantity.replace('.', ',') + ' ' + name;
}

export function priceBase(value: string) {
  const [whole, fraction = ''] = value.split('.');
  return whole.replace(/\B(?=(\d{3})+(?!\d))/g, '.') + ',' + fraction.padEnd(2, '0') + ' EUR';
}
