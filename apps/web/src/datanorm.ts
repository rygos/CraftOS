import type { Directory, Entry, Page } from './catalog';
import type { CatalogContinuation } from './DirectorySeries';
import type { StockControls } from './stock';
import type { SupplierIndex } from './suppliers';
import type { ProtectedApi } from './SignInPanel';
import { decimal } from './prices';

export type PriceProfile = 'datanorm' | 'eldanorm' | 'bmecat';
export const formats = {
  datanorm: {
    name: 'DATANORM', extension: /\.(?!000)\d{3}$/,
    help: 'Version 4 oder 5 · .001 bis .999 · DOS (CP850)'
  },
  eldanorm: {
    name: 'ELDANORM', extension: /\.(?!000)\d{3}$/,
    help: 'Version 0196 · .001 bis .999 · DOS (CP850) · Satzpaare A und B'
  },
  bmecat: {
    name: 'BMEcat', extension: /\.xml$/i,
    help: 'Version 1.2 · Neuer Katalog (T_NEW_CATALOG) · XML'
  }
};

export function eldanormExample() {
  const record = (line: string) => line.padEnd(128) + '\r\n';
  const header = 'V18122026Elektro 01'.padEnd(99) + '11000000'.padEnd(25) + '0196';
  const sender = 'K0000000000000Musterhandel'.padEnd(44) + '0000000000000';
  const article = 'A1'.padEnd(16) + 'DS-12'.padEnd(15) + 'EL-12'.padEnd(15) + 'Druckschalter 12 V';
  const price = 'B 3EL-12'.padEnd(52) + '00001  010000003100000845EUR01012027';
  return [header, sender, article, price.padEnd(117) + '0'].map(record).join('') + '\x1a';
}

export type ImportControls = Pick<StockControls, 'api' | 'busy' | 'run' | 'clear'> & {
  previewPrices: (profile: PriceProfile, file: object, signal: AbortSignal) => Promise<DatanormReport>;
  registry: ProtectedApi;
  showArticle: (number: string) => void;
};
export type Sources = Directory & { suppliers: SupplierIndex };
export type RateGroup = { code: string; count: number };
export type Rate = { group: string; discount: string };
export type Issue = { line: number; code: string };
export type ReviewItem = {
  article: { line: number; number: string; makerNumber: string; name: string; unit: string;
    quantity: number; amount: string; listPrice: boolean; discountGroup: string; discount: string };
  internalNumber: string; productName: string; productRevision: number; priceRevision: number;
  state: 'new' | 'price' | 'same'; unitNet: string;
};
export type DatanormReport = {
  format: string; origin: string | null; reference: string | null; effective: string | null;
  version: number; issued: string | null; currency: string | null; supplementary: number;
  listGroups: RateGroup[]; issues: Issue[]; ticket: string | null; committed: boolean;
  review: { supplier: Entry; manufacturer: Entry; group: Entry; items: ReviewItem[];
    numberContinuation?: CatalogContinuation } | null;
};

export async function loadDirectory(api: ProtectedApi): Promise<Sources> {
  const [suppliers, manufacturers, groups] = await Promise.all([
    api<SupplierIndex>('/purchasing/suppliers'), api<Page<Entry>>('/catalog/manufacturers'),
    api<Page<Entry>>('/catalog/groups')
  ]);
  return { suppliers, manufacturers, groups };
}

const reasons: Record<string, string> = {
  'elda-length': 'ELDANORM benötigt 128 Bytes je Satz, gefolgt von CR und LF. Prüfen Sie auch die Zahl der Sätze.',
  'elda-header': 'Bitte Vorlaufsatz V und Absender K der Version 0196 prüfen.',
  'elda-pair': 'Zu jedem A-Satz gehört ein passender B-Satz mit derselben Artikelreferenz.',
  'elda-price': 'Prüfen Sie Einheit, Nettopreis, Preiseinheit, EUR und das gemeinsame Gültigkeitsdatum.',
  'bme-header': 'Ein neuer BMEcat-Katalog in Version 1.2 mit Lieferant und gültiger Katalogversion ist erforderlich.',
  'bme-xml': 'XML-Aufbau und Pflichtfelder prüfen. Externe Verweise und zusätzliche Elemente sind nicht erlaubt.',
  'bme-price': 'Prüfen Sie Bestelleinheit, Preiseinheit und den positiven Nettopreis (net_customer) in EUR.',
  'supplier-conflict': 'Die Lieferantennummer im Katalog passt nicht zum ausgewählten Lieferanten.',
  size: 'Bitte eine Datei mit Inhalt bis 4 MiB auswählen.',
  limit: 'Maximal 3.000 Artikel und 65.000 Zeilen pro Datei.',
  header: 'Die Datei muss mit dem Vorlaufsatz V einer Artikelliste beginnen.',
  version: 'Unbekannte Version. Bitte DATANORM 4 oder 5 auswählen.',
  date: 'Datum im Vorlaufsatz prüfen.',
  currency: 'Unterstützte Währungen sind EUR, CHF, USD und GBP.',
  length: 'Satzlänge, Feldanzahl und abschließendes Semikolon prüfen.',
  end: 'Endesatz E und die Anzahl aller Zeilen einschließlich V und E prüfen.',
  character: 'Unzulässiges Steuerzeichen. Bitte die DOS-Datei in CP850 prüfen.',
  record: 'Erlaubt sind Artikel sowie begleitende Langtexte und bei Version 4 auch B-Sätze.',
  action: 'Nur Neuanlagen mit Kennzeichen N werden verarbeitet.',
  number: 'Artikelnummer bis 15 Zeichen und Herstellernummer bis 35 Zeichen prüfen.',
  text: 'Der erste Kurztext ist erforderlich. Pro Kurztext sind 40 Zeichen möglich.',
  unit: 'Mengeneinheit mit bis zu vier Zeichen angeben.',
  'price-type': 'Listenpreis mit Kennzeichen 1 oder Nettopreis mit Kennzeichen 2 angeben.',
  'discount-group': 'Rabattgruppe auf höchstens vier Zeichen kürzen.',
  quantity: 'Preiseinheit prüfen. In Version 4 gilt der Code 0 bis 3, in Version 5 die positive Menge.',
  price: 'Preis als positive Anzahl Cent ohne Komma angeben.',
  empty: 'Die Datei enthält keine Artikel.',
  ambiguous: 'Die Artikelnummer ist mehrfach enthalten.',
  'discount-required': 'Rabatt für den Listenpreis ergänzen. Ohne Rabatt bitte 0 eintragen.',
  invalid: 'Nummer, Einheit oder Rabatt prüfen. Nummern und Einheiten dürfen keine Leerzeichen enthalten.',
  'article-conflict': 'Interne Nummer oder Herstellerartikel bereits vergeben. Lieferantenzuordnung prüfen.',
  variant: 'Die Standardvariante ist nicht aktiv.',
  basis: 'Währung oder Einheit weicht vom Artikelstamm ab.',
  older: 'Der letzte Einkaufspreis ist neuer. Bitte den Gültigkeitsbeginn prüfen.'
};

export const message = (issue: Issue) => reasons[issue.code] ?? 'Bitte Eingaben prüfen.';
export const location = (issue: Issue) => issue.line ? 'Zeile ' + issue.line : 'Datei';
export const protocol = (issues: Issue[]) => issues.map(i => location(i) + ' · ' + message(i)).join('\n') + '\n';

export function ratesFor(groups: RateGroup[], values: Map<string, string>): Rate[] {
  return groups.flatMap(({ code }) => {
    const rate = decimal(values.get(code) ?? '');
    return rate ? [{ group: code, discount: rate }] : [];
  });
}

export function matches(item: ReviewItem, query: string) {
  const row = item.article;
  return [item.productName, item.internalNumber, row.name, row.number, row.makerNumber, row.discountGroup]
    .some(field => field.toLocaleLowerCase('de').includes(query.trim().toLocaleLowerCase('de')));
}
