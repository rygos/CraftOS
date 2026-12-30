import { assemblyPath, type AssemblyPage } from './assemblies';
import type { RecordSummary } from './calculations';
import type { CatalogControls, Page } from './catalog';
import type { CustomerPage } from './customers';
import type { Resources, Rights } from './quotes';
import { formsPath, type Forms, type TemplateCompany } from './templates';

export type QuoteSources = { kind: 'missing'; next: string | null } |
  { kind: 'ready'; resources: Resources; customers: CustomerPage };

export async function quoteSources(api: CatalogControls['api'], company: TemplateCompany, rights: Rights,
  request: AbortController, after?: string): Promise<QuoteSources> {
  const { signal } = request;
  signal.throwIfAborted();
  if (!rights.compose) throw 403;
  const forms = await api<Forms>(formsPath(company) + (after ? '?after=' + after : ''), 'GET', undefined, signal);
  signal.throwIfAborted();
  if (!forms.enabled) return { kind: 'missing', next: null };
  if (!forms.print) throw 403;
  // Owners may see a full page of unavailable templates. Only an explicit click loads another page.
  if (!forms.items.some(row => row.available)) return { kind: 'missing', next: forms.next };

  async function read<T>(path: string, body?: object) {
    try {
      return await api<T>(path, body ? 'POST' : 'GET', body, signal);
    } catch (reason) {
      if (reason === 401) request.abort(401);
      throw reason;
    }
  }

  // A fast network failure must not hide a later session or scope denial from the foreground action.
  const results = await Promise.allSettled([
    read<CustomerPage>('/crm/customers/search', {}),
    rights.assemblies ? read<AssemblyPage>(assemblyPath) : null,
    rights.estimates ? read<Page<RecordSummary>>('/sales/estimates') : null
  ]);
  for (const result of results) if (result.status === 'rejected' && result.reason === 401) throw 401;
  for (const result of results) {
    if (result.status === 'rejected' && (result.reason === 403 || result.reason === 404)) throw result.reason;
  }
  signal.throwIfAborted();
  const [customers, assemblies, estimates] = results;
  if (customers.status === 'rejected') throw customers.reason;
  if (assemblies.status === 'rejected') throw assemblies.reason;
  if (estimates.status === 'rejected') throw estimates.reason;
  return { kind: 'ready', customers: customers.value,
    resources: { company, forms, assemblies: assemblies.value, estimates: estimates.value } };
}
