import type { QuoteItem } from './quotes';

type Item = Pick<QuoteItem, 'id' | 'kind' | 'group' | 'name' | 'quantity' | 'unit' | 'unitNet' | 'net' | 'package'>;
type Address = { id: string; kind: string; street: string; postalCode: string; city: string; country: string };
export type Terms = {
  quoteId: string; revision: number; acceptanceId: string; releaseId: string; acceptedAt: string; digest: string;
  companyId: string; company: string; header: string; customerId: string; customerRevision: number;
  customerNumber: string; customerName: string; addresses: Address[]; recipient: string; title: string;
  introduction: string; language: 'de' | 'en'; issued: string; validUntil: string; variantId: string;
  variant: string; currency: string; net: string; items: Item[]; packages: { name: string; net: string }[];
};
export type Conversion = {
  terms: Terms; order: { id: string; number: string; occurredAt: string } | null;
  convertedBy: string | null; canCreate: boolean;
  numberMode?: 'standard' | 'automatic' | 'manual'; seriesRevision?: number; numberExhausted?: boolean;
};

export const conversionPath = (quote: string) => '/projects/orders/from-quote/' + quote;
export const orderRequest = ({ companyId, revision, acceptanceId }: Terms) => ({ companyId, revision, acceptanceId });
