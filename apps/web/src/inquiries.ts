import type { Entry } from './catalog';
import { purchasesPath } from './purchases';

export type InquiryTarget = { demandId: string } | { productId: string; variantId?: string };
export type Bidder = Entry & { article: string; source: 'test' | 'partner' | 'missing' };
export type InquiryOptions = {
  demandId: string | null; productId: string; number: string; name: string;
  variants: { id: string; name: string; code: string }[]; variantId: string | null;
  unit: string | null; currency: string | null; quantity: string | null;
  problem: 'variant' | 'basis' | 'unit' | null; suppliers: Bidder[];
};
type Offer = {
  asOf: string; expiresAt: string; pack: string; priceQuantity: number; baseQuantity: string;
  netPrice: string; unitNet: string; totalNet: string; available: string; complete: boolean;
};
export type Answer = {
  requestId: string; supplier: Bidder;
  problem: 'invalid' | 'expired' | 'timeout' | 'unavailable' | 'changed' | null; offer: Offer | null;
};
export type Comparison = {
  checkedAt: string; quantity: string; unit: string; currency: string; answers: Answer[];
};
export type Snapshot = { comparison: Comparison; started: number; monotonic: number };
export const inquiryPath = (company: string) => purchasesPath(company) + '/inquiries';

export function currentOffers(snapshot: Snapshot, clock: number, monotonic: number) {
  const { comparison } = snapshot;
  const elapsed = Math.max(0, clock - snapshot.started, monotonic - snapshot.monotonic);
  const now = Date.parse(comparison.checkedAt) + elapsed;
  const answers = comparison.answers.map((row): Answer => {
    if (!row.offer || Date.parse(row.offer.expiresAt) > now) return row;
    return { ...row, problem: 'expired', offer: null };
  });
  const complete = answers.flatMap(row => row.offer?.complete ? [row.offer.totalNet] : []);
  const cheapest = complete.reduce<string | null>((best, total) =>
    best === null || BigInt(total.replace('.', '')) < BigInt(best.replace('.', '')) ? total : best, null);
  return { answers, now, cheapest, count: complete.length };
}
