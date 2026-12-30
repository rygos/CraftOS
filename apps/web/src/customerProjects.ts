import type { Page } from './catalog';
import { projectPath, type ProjectFile } from './projects';
import type { Company } from './sales';
import type { ProtectedApi } from './SignInPanel';

type Project = ProjectFile['project'];
export type CustomerProjects = Page<Project> & { companies: Company[] };
const guid = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i;

export function readOnlyProjectApi(api: ProtectedApi): ProtectedApi {
  return (path, method = 'GET', body, signal) => {
    if (method !== 'GET' || body !== undefined) throw 403;
    return api(path, method, undefined, signal);
  };
}

export async function customerProjects(api: ProtectedApi, customerId: string, signal: AbortSignal, after?: string) {
  if (!guid.test(customerId) || (after && !guid.test(after))) throw 404;
  const page = await api<CustomerProjects>(projectPath(customerId) + (after ? '?after=' + after : ''), 'GET', undefined, signal);
  signal.throwIfAborted();
  if (page.items.some(row => !guid.test(row.id) || row.customerId !== customerId ||
      !guid.test(row.companyId) || page.companies.filter(c => c.id === row.companyId).length !== 1) ||
      new Set(page.items.map(row => row.id)).size !== page.items.length) throw 404;
  return page;
}

export function checkProject(file: ProjectFile, selected: Project, site: string | null) {
  const row = file.project;
  if (row.id !== selected.id || row.customerId !== selected.customerId ||
      row.companyId !== selected.companyId || file.siteId !== site) throw 404;
  return file;
}

export async function customerFile(api: ProtectedApi, customerId: string, row: Project, signal: AbortSignal) {
  if (!guid.test(customerId) || row.customerId !== customerId || !guid.test(row.id)) throw 404;
  const data = await api<ProjectFile>(projectPath(customerId) + '/' + row.id + '/file', 'GET', undefined, signal);
  signal.throwIfAborted();
  return checkProject(data, row, null);
}
