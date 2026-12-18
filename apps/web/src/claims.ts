import type { Tone } from './design';
import { deliveryPath, type Delivery, type Lot, type Place } from './goods';

type Note = { actor: string; recordedAt: string };
type Status = 'open' | 'returned' | 'review' | 'approved' | 'declined' | 'cancelled';
export type ClaimAction = 'cancel' | 'dispatch' | 'credit' | 'approve' | 'decline';
type Event = Note & {
  revision: number; action: ClaimAction; reason: string; reference: string | null; net: string | null;
};
export type Claim = Note & {
  id: string; quantity: string; reason: string; status: Status; canReview: boolean;
  dispatch: Note & { reference: string; sequence: number | null } | null; history: Event[];
};
export type ClaimSheet = {
  receiptId: string; received: string; open: string; returned: string; available: string; stocked: boolean;
  rights: { edit: boolean; return: boolean; credit: boolean; approve: boolean }; items: Claim[];
};
export type Receipt = { shipment: Delivery; lot: Lot; place: Place };
export type ClaimEdit = { kind: 'open' } | { kind: ClaimAction; claim: Claim };

export const claimStates: Record<Status, [string, Tone]> = {
  open: ['Offen', 'warning'], returned: ['Zurückgesendet', 'neutral'], review: ['Gutschrift prüfen', 'warning'],
  approved: ['Gutschrift freigegeben', 'success'], declined: ['Gutschrift abgelehnt', 'danger'],
  cancelled: ['Zurückgezogen', 'neutral']
};

export const claimPath = (company: string, file: Delivery, lot: Lot) =>
  deliveryPath(company, file.orderId, file.demand.id) + '/receipts/' + lot.id + '/claims';

export function canViewClaims(lot: Lot, place: Place, rights: Delivery['rights']) {
  return rights.claims && (lot.status === 'rejected' || (lot.status === 'accepted' && (!place.accountId || !!lot.posting)));
}

export function claimActions(claim: Pick<Claim, 'status' | 'canReview'>, rights: ClaimSheet['rights']) {
  const actions: ClaimAction[] = [];
  if (claim.status === 'open') {
    if (rights.return) actions.push('dispatch');
    if (rights.edit) actions.push('cancel');
  }
  if ((claim.status === 'returned' || claim.status === 'declined') && rights.credit) actions.push('credit');
  if (claim.status === 'review' && rights.approve && claim.canReview) actions.push('approve', 'decline');
  return actions;
}

export const claimLabels = {
  open: 'Reklamation erfassen', dispatch: 'Rücksendung erfassen', credit: 'Gutschrift erfassen',
  cancel: 'Reklamation zurückziehen', approve: 'Gutschrift freigeben', decline: 'Gutschrift ablehnen'
};
