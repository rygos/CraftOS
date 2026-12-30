import { companyPath, sourcePath, type FileState, type Order, type Party, type Source } from './billing';
import type { ContractFile, ContractVersion } from './contracts';
import type { RegisterItem } from './projects';
import type { ProtectedApi } from './SignInPanel';

const guid = (value: string) => typeof value === 'string' && /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(value);
const revision = (value: number) => Number.isSafeInteger(value) && value > 0;

export function draftEligible(item: RegisterItem, { order, versions }: ContractFile) {
  const current = versions.at(-1);
  return item.canReadContract && item.archived === false && item.fromQuote === true && order.fromQuote === true &&
    item.id === order.id && item.customerId === order.customerId && item.companyId === order.companyId &&
    current?.work.currency === 'EUR' && [item.id, item.companyId, item.customerId, current.id].every(guid) && revision(current.number);
}

function checkOrder(order: Order, item: RegisterItem, current: ContractVersion) {
  if (order.orderId !== item.id || order.companyId !== item.companyId || order.customerId !== item.customerId) throw 404;
  const { work } = current;
  if (order.contractId !== current.id || order.edition !== current.number || order.agreedDate !== work.delivery ||
      order.net !== work.net || !work.lines.length || order.lines.length !== work.lines.length ||
      work.lines.some(({ name, quantity, unit, net }, i) => {
        const row = order.lines[i];
        return row.name !== name || row.quantity !== quantity || row.unit !== unit || row.net !== net;
      })) throw 409;
}

function checkRecipient(party: Party, current: Party) {
  if (!guid(current.recipientId) || !guid(current.addressId) || !revision(current.customerRevision) ||
      !revision(current.recipientRevision) || party.customerId !== current.customerId || party.recipientId !== current.recipientId ||
      party.addressId !== current.addressId || party.customerRevision !== current.customerRevision ||
      party.recipientRevision !== current.recipientRevision) throw 409;
}

export async function orderDraft(api: ProtectedApi, item: RegisterItem, current: ContractVersion, signal: AbortSignal) {
  signal.throwIfAborted();
  const path = companyPath(item.companyId);
  const { order, recipient, fileId } = await api<Source>(sourcePath(path, item.customerId, item.id), 'GET', undefined, signal);
  signal.throwIfAborted();
  checkOrder(order, item, current);
  if (recipient.party.customerId !== item.customerId) throw 404;
  if (fileId === null) return null;
  if (!guid(fileId)) throw 404;
  if (recipient.current !== true || !recipient.route || !revision(recipient.route.revision)) throw 409;
  checkRecipient(recipient.route.party, recipient.party);
  const file = await api<FileState>(path + '/files/' + fileId, 'GET', undefined, signal);
  signal.throwIfAborted();
  if (file.id !== fileId) throw 404;
  checkOrder(file.terms.order, item, current);
  if (file.status !== 'draft' || file.approval || file.invoices.length || file.terms.correction) return null;
  if (!revision(file.revision) || file.terms.route.revision !== recipient.route.revision) throw 409;
  checkRecipient(file.terms.route.party, recipient.party);
  return file;
}
