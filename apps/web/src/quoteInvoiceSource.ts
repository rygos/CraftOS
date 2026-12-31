import { companyPath, sourcePath, type BillingIndex, type FileState, type DraftRule, type Source, type SubmittedTerms } from './billing';
import type { DraftAttempts } from './draftAttempts';
import type { ContractFile } from './contracts';
import { conversionPath, type Conversion } from './orderBasis';
import { checkOrder, checkRecipient, checkRoute } from './orderDraft';
import type { Quote } from './quotes';
import type { ProtectedApi } from './SignInPanel';

export type InvoiceSession = {
  actor: string; tenant: string; drafts: DraftAttempts; deadline: number; current: () => boolean;
};
type Selection = Pick<Quote, 'companyId' | 'id' | 'customer' | 'revision' | 'state' | 'acceptedRevision' | 'currency'> & {
  variants: { id: string }[];
};
type Basis = Omit<Conversion, 'order'> & { order: ContractFile['order'] | null };
const id = (v: string) => typeof v === 'string' && /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v) &&
  v !== '00000000-0000-0000-0000-000000000000';
const revision = (v: number) => Number.isSafeInteger(v) && v > 0;

export async function quoteInvoice(quote: Selection, api: ProtectedApi) {
  const { companyId, revision: version, customer: { id: customerId } } = quote;
  if (quote.state !== 'accepted' || quote.currency !== 'EUR' || !revision(version) ||
      (quote.acceptedRevision != null && quote.acceptedRevision !== version) ||
      ![companyId, customerId, quote.id].every(id)) throw 409;
  const path = companyPath(companyId);
  const fromQuote = conversionPath(quote.id) + '?companyId=' + companyId + '&revision=' + version;

  async function basis() {
    // GET rechecks the accepted revision and its immutable order origin. Never convert.
    const { order, terms } = await api<Basis>(fromQuote);
    if (!order || order.fromQuote !== true || !id(order.id) || order.companyId !== companyId ||
        order.customerId !== customerId || terms.quoteId !== quote.id || terms.revision !== version ||
        terms.companyId !== companyId || terms.customerId !== customerId || terms.currency !== 'EUR' ||
        ![terms.acceptanceId, terms.releaseId, terms.variantId].every(id) || !/^[0-9A-F]{64}$/.test(terms.digest) ||
        quote.variants.filter(v => v.id === terms.variantId).length !== 1) throw 409;
    return { order, terms };
  }

  async function access() {
    const index = await api<BillingIndex>('/billing');
    const companies = index.companies.filter(c => c.id === companyId);
    if (index.rights.edit !== true || companies.length !== 1) throw 403;
    return { index, company: companies[0] };
  }

  const { order, terms } = await basis();
  await access();
  const link = '/customers/' + customerId + '/orders/' + order.id;
  const contract = await api<ContractFile>('/projects' + link + '/contract');
  const edition = contract.versions.at(-1);
  if (contract.order.fromQuote !== true || contract.order.id !== order.id || contract.order.customerId !== customerId ||
      contract.order.companyId !== companyId || contract.order.title !== order.title || contract.order.number !== order.number ||
      !edition || !id(edition.id) || !revision(edition.number) || edition.work.currency !== 'EUR') throw 409;

  const source = async () => {
    const data = await api<Source>(sourcePath(path, customerId, order.id));
    const { party, route, current } = data.recipient;
    checkOrder(data.order, { ...order, name: order.title }, edition);
    if (data.fileId !== null || current !== true || !route || !revision(route.revision) ||
        party.customerId !== customerId || !id(party.recipientId) || !id(party.addressId)) throw 409;
    checkRecipient(route.party, party);
    return { data, route };
  };

  const first = await source();
  const again = await basis();
  if (again.order.id !== order.id || again.order.title !== order.title || again.order.number !== order.number ||
      again.terms.acceptanceId !== terms.acceptanceId ||
      again.terms.releaseId !== terms.releaseId || again.terms.variantId !== terms.variantId ||
      again.terms.digest !== terms.digest) throw 409;
  const { index, company } = await access();
  const fresh = await source();
  checkRoute(first.route, fresh.route);
  const query = new URLSearchParams({ quoteId: quote.id, quoteRevision: String(version),
    contractId: edition.id, edition: String(edition.number), recipientId: fresh.route.party.recipientId,
    routeRevision: String(fresh.route.revision) });
  const rules = await api<DraftRule[]>(sourcePath(path, customerId, order.id) + '/draft-rules-v1?' + query);
  if (!Array.isArray(rules) || !rules.length || rules.some(rule => !revision(rule.revision))) throw 409;
  // The editor trims before sending. Match .NET Trim / IsNullOrWhiteSpace on the transmitted text.
  const trim = (text: string) => text.replace(/^\p{White_Space}+|\p{White_Space}+$/gu, '');
  const optional = (text: string | null) => text && trim(text) || null;
  const checkDraft = (file: FileState, actor: string, sent: SubmittedTerms) => {
    if (!file || !id(file.id) || file.preparedBy !== actor || file.revision !== 1 || file.status !== 'draft' ||
        file.approval !== null || file.invoices.length || file.terms.correction) throw 409;
    const saved = file.terms;
    if (saved.rule.revision !== sent.ruleRevision || !rules.some(rule => rule.revision === sent.ruleRevision) ||
        saved.subject !== trim(sent.subject) || saved.serviceDate !== sent.serviceDate ||
        saved.months !== sent.months || saved.until !== sent.until || saved.propertyService !== sent.propertyService ||
        saved.orderReference !== optional(sent.orderReference) || saved.note !== optional(sent.note)) throw 409;
    checkOrder(file.terms.order, { ...order, name: order.title }, edition);
    checkRoute(file.terms.route, fresh.route);
  };
  return { index, company, path, page: { rules }, source: fresh.data, checkDraft };
}
