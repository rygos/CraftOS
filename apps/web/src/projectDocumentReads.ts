import { path, type DocumentEntry, type DocumentPage } from './documents';
import type { ProjectFile } from './projects';
import type { ProtectedApi } from './SignInPanel';

type Project = ProjectFile['project'];
const guid = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i;

function checkRow(row: DocumentEntry, project: Project) {
  if (!row?.links || !row.file || !guid.test(row.id) || !guid.test(row.file.id) || row.file.state !== 'ready' ||
      typeof row.file.digest !== 'string' || !/^[0-9a-f]{64}$/.test(row.file.digest) ||
      !Number.isSafeInteger(row.file.version) || row.file.version < 1 ||
      !guid.test(project.id) || !guid.test(project.customerId) ||
      (row.links.propertyId != null && !guid.test(row.links.propertyId)) ||
      (row.links.equipmentId != null && (!row.links.propertyId || !guid.test(row.links.equipmentId))) ||
      row.links.customerId !== project.customerId || row.links.projectId !== project.id) throw 404;
}

export async function projectDocuments(api: ProtectedApi, project: Project, signal: AbortSignal, after?: string) {
  if (!guid.test(project.id) || !guid.test(project.customerId) || (after && !guid.test(after))) throw 404;
  signal.throwIfAborted();
  const page = await api<DocumentPage>(path + '?projectId=' + project.id + (after ? '&after=' + after : ''), 'GET', undefined, signal);
  signal.throwIfAborted();
  for (const row of page.items) checkRow(row, project);
  if (new Set(page.items.map(row => row.id)).size !== page.items.length) throw 404;
  return page;
}

export async function projectDocument(api: ProtectedApi, project: Project, selected: DocumentEntry, signal: AbortSignal) {
  checkRow(selected, project);
  signal.throwIfAborted();
  const fresh = await api<DocumentEntry>(path + '/' + selected.id, 'GET', undefined, signal);
  signal.throwIfAborted();
  checkRow(fresh, project);
  if (fresh.id !== selected.id || fresh.file.id !== selected.file.id || fresh.file.version !== selected.file.version ||
      fresh.file.digest !== selected.file.digest ||
      fresh.links.propertyId !== selected.links.propertyId || fresh.links.equipmentId !== selected.links.equipmentId) throw 404;
  return fresh;
}
