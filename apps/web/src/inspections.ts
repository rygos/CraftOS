import type { Drawing } from './approvals';
import type { DocumentEntry } from './documents';
import type { FileControls, Person, WorkPackage } from './projects';

export type Part = {
  packageId: string; title: string; trade: string; siteId: string; site: string; originalId: string; originalDate: string;
};
type Signature = { signedName: string; ink: Drawing | null };
export type Proof = Signature & { handoverId: string; digest: string };
type Protocol = { date: string; kind: 'partial' | 'final'; scope: string; reservations: string | null };
type Trace = { actorId: string; occurredAt: string };
export type Handover = Protocol & Trace & { id: string; parts: Part[] };
export type Photo = { documentId: string; versionId: string };
export type Evidence = Photo & { version: number; digest: string };

export const actions = {
  opened: 'Mangel erfasst', reassigned: 'Zuständigkeit oder Frist geändert',
  reported: 'Behebung gemeldet', returned: 'Zurück zur Nacharbeit', confirmed: 'Erledigung bestätigt'
};
export const statuses = { open: 'Offen', reported: 'Prüfung ausstehend', closed: 'Bestätigt' };
export const grounds = { acceptance: 'Abnahmedatum', agreement: 'Vereinbarter Beginn', review: 'Erneut prüfen' };

type Event = Trace & {
  action: keyof typeof actions; date: string; note: string; responsible: Person; due: string;
  photo: Evidence | null; hasPhoto: boolean;
};
type Target = { handoverId: string; packageId: string };
type Assignment = { responsibleId: string; due: string };
type Finding = Target & { place: string; description: string; found: string };
export type Defect = Finding & {
  id: string; state: keyof typeof statuses; responsible: Person; due: string; history: Event[];
  canReport: boolean; canVerify: boolean;
};
type WarrantyTerms = Target & {
  basis: keyof typeof grounds; reference: string; start: string | null; end: string | null; reason: string;
};
export type Warranty = WarrantyTerms & Trace;
export type InspectionLog = {
  rights: { record: boolean; proof: boolean; defects: boolean; report: boolean; verify: boolean; warranty: boolean; photos: boolean };
  handovers: Handover[]; defects: Defect[]; warranties: Warranty[]; today: string;
};

export type InspectionChange =
  | { handover: Protocol & Signature & { packageIds: string[]; confirmed: boolean } }
  | { defect: Finding & Assignment & { photo: Photo } }
  | { reassign: Assignment & { defectId: string; reason: string } }
  | { repair: { defectId: string; date: string; work: string; photo: Photo | null } }
  | { review: { defectId: string; date: string; accepted: boolean; note: string } }
  | { warranty: WarrantyTerms };

export type InspectionControls = FileControls & {
  log: InspectionLog;
  save: (data: InspectionChange, message: string, done: (next: InspectionLog) => void) => void;
};

export const handoverName = (item: Handover) => item.kind === 'partial' ? 'Teilabnahme' : 'Gesamtabnahme';
export const partName = (p: Part) => p.site + ' · ' + p.title;

export function acceptedParts(handovers: Handover[]) {
  return handovers.flatMap(h => h.parts.filter(p => p.originalId === h.id));
}

export function remaining(packages: WorkPackage[], handovers: Handover[]) {
  const prior = new Set(acceptedParts(handovers).map(p => p.packageId));
  return packages.filter(p => p.done && !prior.has(p.id));
}

export function warrantyItems(items: Warranty[], part: Part) {
  return items.filter(w => w.handoverId === part.originalId && w.packageId === part.packageId);
}

export function deadline(entry: Warranty | undefined, today: string) {
  if (!entry || !entry.start || !entry.end) return { text: 'Grundlage offen', tone: 'neutral' } as const;
  if (today < entry.start) return { text: 'Vorgemerkt', tone: 'neutral' } as const;
  if (today > entry.end) return { text: 'Enddatum verstrichen', tone: 'warning' } as const;
  if (today === entry.end) return { text: 'Endet heute', tone: 'warning' } as const;
  return { text: 'Laufzeit aktiv', tone: 'success' } as const;
}

export const isLate = (item: Defect, today: string) => item.state === 'open' && item.due < today;
export const photoFor = (site: string, project: string) => (row: DocumentEntry) =>
  row.team && !row.incoming && row.file.format === 'png' && row.file.state === 'ready' &&
  row.links.projectId === project && row.links.propertyId === site && !row.links.equipmentId;

export function photoSize(width: number, height: number) {
  if (width < 1 || height < 1 || width * height > 50_000_000) throw 400;
  const scale = Math.min(1, 1200 / Math.max(width, height), Math.sqrt(900_000 / (width * height)));
  return { width: Math.max(1, Math.round(width * scale)), height: Math.max(1, Math.round(height * scale)) };
}
