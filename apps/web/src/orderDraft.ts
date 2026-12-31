import { companyPath, sourcePath, type FileState, type Order, type Party, type Route, type Source } from './billing';
import type { ContractFile, ContractVersion } from './contracts';
import type { RegisterItem } from './projects';
import type { ProtectedApi } from './SignInPanel';

const guid = (value: string) => typeof value === 'string' && /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(value);
const revision = (value: number) => Number.isSafeInteger(value) && value > 0;

export function draftEligible(item: RegisterItem, { order, versions }: ContractFile) {
  const current = versions.at(-1);
  return item.canReadContract && item.archived === false && item.fromQuote === true && order.fromQuote === true &&
    item.name === order.title && item.number === order.number &&
    item.id === order.id && item.customerId === order.customerId && item.companyId === order.companyId &&
    current?.work.currency === 'EUR' && [item.id, item.companyId, item.customerId, current.id].every(guid) && revision(current.number);
}

export function checkOrder(order: Order, item: Pick<RegisterItem, 'id' | 'name' | 'number' | 'customerId' | 'companyId'>,
  current: ContractVersion) {
  if (order.orderId !== item.id || order.companyId !== item.companyId || order.customerId !== item.customerId) throw 404;
  const { work } = current;
  // ContractRules.Work and InvoiceRules.Text already trim position names on the server.
  if (order.number !== item.number || order.title !== item.name ||
      order.contractId !== current.id || order.edition !== current.number || order.agreedDate !== work.delivery ||
      order.net !== work.net || !work.lines.length || order.lines.length !== work.lines.length ||
      work.lines.some(({ name, quantity, unit, net }, i) => {
        const row = order.lines[i];
        return row.name !== name || row.quantity !== quantity || row.unit !== unit || row.net !== net;
      })) throw 409;
}

export function checkRecipient(party: Party, current: Party) {
  if (!guid(current.recipientId) || !guid(current.addressId) || !revision(current.customerRevision) ||
      !revision(current.recipientRevision) || party.customerId !== current.customerId || party.recipientId !== current.recipientId ||
      party.addressId !== current.addressId || party.customerRevision !== current.customerRevision ||
      party.recipientRevision !== current.recipientRevision || party.name !== current.name || party.kind !== current.kind ||
      party.number !== current.number || party.address.street !== current.address.street ||
      party.address.postalCode !== current.address.postalCode || party.address.city !== current.address.city ||
      party.address.country !== current.address.country) throw 409;
}

export function checkRoute(saved: Route, current: Route) {
  if (saved.revision !== current.revision || saved.kind !== current.kind || saved.email !== current.email ||
      saved.buyerReference !== current.buyerReference || saved.vendorNumber !== current.vendorNumber ||
      saved.evidence !== current.evidence || saved.verifiedBy !== current.verifiedBy || saved.verifiedAt !== current.verifiedAt) throw 409;
  checkRecipient(saved.party, current.party);
}

export async function orderDraft(api: ProtectedApi, item: RegisterItem, current: ContractVersion, signal: AbortSignal) {
  const path = companyPath(item.companyId);
  const lookup = sourcePath(path, item.customerId, item.id);
  async function readSource() {
    signal.throwIfAborted();
    const { order, recipient, fileId } = await api<Source>(lookup, 'GET', undefined, signal);
    signal.throwIfAborted();
    checkOrder(order, item, current);
    if (recipient.party.customerId !== item.customerId) throw 404;
    if (fileId === null) return null;
    if (!guid(fileId)) throw 404;
    if (recipient.current !== true || !recipient.route || !revision(recipient.route.revision)) throw 409;
    checkRecipient(recipient.route.party, recipient.party);
    return { fileId, route: recipient.route };
  }

  const source = await readSource();
  signal.throwIfAborted();
  if (!source) return null;
  const file = await api<FileState>(path + '/files/' + source.fileId, 'GET', undefined, signal);
  signal.throwIfAborted();
  if (file.id !== source.fileId) throw 404;
  checkOrder(file.terms.order, item, current);
  if (file.status !== 'draft' || file.approval || file.invoices.length || file.terms.correction) return null;
  if (!revision(file.revision)) throw 409;
  checkRoute(file.terms.route, source.route);

  // The file alone does not reauthorize the accepted contract, offer basis or customer.
  const fresh = await readSource();
  signal.throwIfAborted();
  if (!fresh || fresh.fileId !== file.id) throw 409;
  checkRoute(file.terms.route, fresh.route);
  return file;
}
