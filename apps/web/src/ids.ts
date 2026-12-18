import type { Demand, Revision } from './purchases';

export type ShopSession = {
  id: string; supplier: Revision['supplier']; shopUrl: string | null; hookUrl: string; expires: string; returned: boolean;
};
export type Example = {
  article: string; quantity: string; unit: string; price: string; basis: string;
};
type Quote = {
  requestId: string; position: number; supplierItem: string; quantity: string; unit: string;
  priceBasis: string; netPrice: string | null; title: string | null; notice: string | null;
};
export type Match = {
  quote: Quote; article: Demand['article'] | null; unitNet: string | null; net: string | null;
  problem: 'article' | 'basis' | 'variant' | 'price' | null;
};
export type ShopDraft = {
  issued: string | null; digest: string | null; demandIds: string[] | null;
  review: { supplier: Revision['supplier']; items: Match[]; total: string | null } | null;
};

export const examples: Example[] = [
  { article: 'IDS-15', quantity: '5,5', unit: 'MTR', price: '87,45', basis: '25' },
  { article: 'IDS-22', quantity: '2', unit: 'PCE', price: '6,30', basis: '1' },
];

export const titleFor = (code: string) => {
  switch (code.trim().toUpperCase()) {
    case 'IDS-15': return 'Kupferrohr 15 mm';
    case 'IDS-22': return 'Eckventil 22 mm';
    default: return '';
  }
};

export function testBasket(supplier: string, rows: Example[], issued: string) {
  const ns = 'http://www.itek.de/Shop-Anbindung/Warenkorb/';
  const xml = document.implementation.createDocument(ns, 'Warenkorb');
  function add(parent: Element, name: string, text?: string) {
    const element = xml.createElementNS(ns, name);
    if (text) element.textContent = text;
    return parent.appendChild(element);
  }
  const header = add(xml.documentElement, 'WarenkorbInfo');
  add(header, 'Date', issued);
  add(header, 'Time', '12:00:00');
  add(header, 'RueckgabeKZ', 'Warenkorbrückgabe');
  add(header, 'Version', '2.5');
  const order = add(xml.documentElement, 'Order');
  const info = add(order, 'OrderInfo');
  add(info, 'ModeOfShipment', 'Lieferung');
  add(info, 'Cur', 'EUR');
  add(add(order, 'SupplierInfo'), 'IDNo', supplier);
  for (const row of rows) {
    const item = add(order, 'OrderItem');
    const number = row.article.trim().toUpperCase();
    const title = titleFor(number);
    add(item, 'ArtNo', number);
    add(item, 'Qty', row.quantity.replace(',', '.'));
    add(item, 'QU', row.unit.trim().toUpperCase());
    if (title) add(item, 'Kurztext', title);
    if (row.price) add(item, 'NetPrice', row.price.replace(',', '.'));
    add(item, 'PriceBasis', row.basis.replace(',', '.'));
    if (number === 'IDS-15') add(item, 'Hinweis', 'Bitte Längen prüfen');
  }
  return new XMLSerializer().serializeToString(xml);
}

export async function returnTestCart(session: ShopSession, xml: string, signal: AbortSignal) {
  const hook = new URL(session.hookUrl);
  if (session.shopUrl || hook.origin !== location.origin) throw 400;
  const body = new FormData();
  body.append('warenkorb', xml);
  const response = await fetch(hook, {
    method: 'POST', credentials: 'omit', cache: 'no-store', redirect: 'error', body,
    signal: AbortSignal.any([signal, AbortSignal.timeout(12000)]),
  });
  if (response.status !== 204 && response.status !== 404) throw response.status;
}
