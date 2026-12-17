import type { QuoteItem } from './quotes';

export const quoteStates = {
  draft: 'Entwurf', released: 'Freigegeben', withdrawn: 'Zurückgezogen', accepted: 'Angenommen'
} as const;
export type QuoteState = keyof typeof quoteStates;
export type Approval = {
  tenantId: string; state: QuoteState; current: number; canRelease: boolean; canWithdraw: boolean; canReadProof: boolean;
  acceptedRevision: number | null; canReadOrder: boolean;
  release: { id: string; userId: string; actorId: string; language: 'de' | 'en'; occurredAt: string; reason: string;
    withdrawnBy: string | null; withdrawnAt: string | null; withdrawalReason: string | null } | null;
};
export type PortalRow = {
  releaseId: string; title: string; company: string; revision: number; validUntil: string; accepted: boolean;
};
export type Point = { x: number; y: number };
export type Drawing = Point[][];
export type PublishedVariant = {
  id: string; name: string; net: string; declaration: string;
  items: Pick<QuoteItem, 'id' | 'kind' | 'group' | 'selected' | 'quantity' | 'unit' | 'unitNet' | 'net' | 'package' | 'name'>[];
  packages: { name: string; net: string }[];
};
export type PublishedOffer = {
  id: string; revision: number; language: 'de' | 'en'; currency: string; issued: string; validUntil: string;
  title: string; company: string; header: string; brand: string; logo: string | null;
  recipient: string; introduction: string; variants: PublishedVariant[];
};
export type Publication = { releaseId: string; digest: string; offer: PublishedOffer; accepted: boolean };
export type Receipt = {
  offer: PublishedOffer; acceptance: {
    id: string; quoteId: string; revision: number; releaseId: string; userId: string; variantId: string;
    digest: string; declaration: string; currency: string; net: string; variant: string; acceptedAt: string;
    signedName: string; ink: Drawing | null;
  };
};
export const accountPattern = '[a-fA-F0-9]{8}-[a-fA-F0-9]{4}-[a-fA-F0-9]{4}-[a-fA-F0-9]{4}-[a-fA-F0-9]{12}';

export function point(x: number, y: number, rect: Pick<DOMRect, 'width' | 'height' | 'left' | 'top'>): Point {
  const scale = (relative: number, extent: number, limit: number) =>
    Math.min(limit, Math.max(0, Math.round(relative / extent * limit)));
  return { x: scale(x - rect.left, rect.width, 640), y: scale(y - rect.top, rect.height, 200) };
}

export function signatureRequest(publication: Publication, selected: PublishedVariant, name: string,
  confirmed: boolean, ink: Drawing) {
  const offer = publication.offer;
  return { quoteId: offer.id, revision: offer.revision, variantId: selected.id, digest: publication.digest,
    currency: offer.currency, net: selected.net, signedName: name.trim(), confirmed, ink: ink.length ? ink : null };
}
