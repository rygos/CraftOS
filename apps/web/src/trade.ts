import type { ShopDraft } from './ids';

export type Profile = 'omd' | 'shk' | 'open' | 'ugl' | 'oci' | 'opd';
export type Route = { standard: string; release: string | null; local: boolean };
export type TradeLink = {
  companyId: string; company: string; supplierId: string; supplier: string; number: string; article: string;
  routes: (Route & { id: Profile })[];
};
export type TradeOptions = { links: TradeLink[]; today: string };
export type TradeProduct = {
  supplierPid: string; manufacturerPid: string; description: string; dataSheet: string | null; drawing: string | null;
  parts: { position: number; number: string; quantity: number; description: string }[];
};
export type TradeResult = {
  standard: string; reference: string | null; status: 'received' | 'review' | 'blocked'; test: true;
  problem: 'inactive' | 'basis' | 'message' | 'connection' | 'timeout' | null;
  product: TradeProduct | null; cart: ShopDraft | null;
  company: { server: string; id: string; name: string; street: string | null; postalCode: string | null;
    city: string | null; country: string | null } | null;
};

export const tradePath = (product: string) => '/trade/products/' + product;

export const problems = {
  inactive: 'Für diesen Lieferanten fehlt eine freigegebene, kompatible Testverbindung. Bitte die Einrichtung prüfen.',
  basis: 'Wählen Sie eine aktive Variante mit Basiseinheit und Preisbasis in EUR. Bei mehreren Varianten benötigen UGL und OCI die Standardvariante.',
  message: 'Die Artikelreferenz ist unbekannt oder die Antwort passt nicht zum vereinbarten Format. Prüfen Sie die Zuordnung und die Nachricht.',
  connection: 'Die Testgegenstelle ist nicht erreichbar. Prüfen Sie die Verbindung und versuchen Sie es erneut.',
  timeout: 'Die Gegenstelle hat nicht rechtzeitig geantwortet. Starten Sie den Abruf erneut.',
};
