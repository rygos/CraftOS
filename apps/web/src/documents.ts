import type { Page } from './catalog';

export const path = '/documents';
export const categories = { report: 'Protokoll · 7 Tage', invoice: 'Rechnung · 14 Tage', contract: 'Vertrag · 30 Tage' };
export const states = {
  pending: 'Prüfung ausstehend', unavailable: 'Prüfung oder Ablage nicht verfügbar',
  rejected: 'Datei gesperrt', ready: 'Geprüft und abgelegt'
};
export type DocumentLinks = { customerId: string; propertyId?: string; projectId?: string; equipmentId?: string };
export type Folder = { name: string; links: DocumentLinks };
export type DocumentEntry = {
  id: string; links: DocumentLinks; labels: { customer: string; property: string | null; project: string | null; equipment: string | null };
  title: string; team: boolean; revision: number; category: keyof typeof categories | null;
  documentDate: string | null; dueOn: string | null; completed: boolean; assignedToMe: boolean; createdAt: string;
  file: { id: string; version: number; fileName: string; format: 'png' | 'txt' | 'pdf' | 'odt'; size: number;
    state: keyof typeof states; checkedAt: string | null; digest: string | null; parentId: string | null; reason: string | null };
  canClassify: boolean; canRetry: boolean; canComplete: boolean; canEdit: boolean; incoming: boolean;
};
export type Recognition = { versionId: string; digest: string; text: string; pages: number;
  confidence: number; engine: string; createdAt: string };
export type VersionPage = {
  items: { file: DocumentEntry['file']; createdAt: string; recognized: boolean }[];
  before: number | null;
};
export type DocumentPage = Page<DocumentEntry> & { edit: boolean; classify: boolean; team: boolean; equipment: boolean };
export type Reminder = { id: string; documentId: string; dueOn: string };

export function foldersOf(row: DocumentEntry): Folder[] {
  const { customerId, propertyId, equipmentId, projectId } = row.links;
  const labels = row.labels;
  const folders: Folder[] = [{ name: 'Kunde · ' + labels.customer, links: { customerId } }];
  if (projectId) folders.push({ name: 'Projekt · ' + labels.project, links: { customerId, projectId } });
  if (propertyId) folders.push({ name: 'Objekt · ' + labels.property, links: { customerId, propertyId } });
  if (equipmentId && propertyId) folders.push({ name: 'Anlage · ' + labels.equipment, links: { customerId, propertyId, equipmentId } });
  return folders;
}

export const date = (value: string) => value.split('-').reverse().join('.');
export const today = () => new Date().toISOString().slice(0, 10);
