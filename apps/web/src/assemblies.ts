import type { Entry, Page, Target } from './catalog';

export const assemblyPath = '/catalog/assemblies';
export const kinds = { kit: 'Stückliste', package: 'Leistungspaket', service: 'Leistung' };
export type AssemblyKind = keyof typeof kinds;
export type Assembly = Entry & {
  editionId: string; kind: AssemblyKind; unit: string; revision: number; variantId: string | null;
};
export type AssemblyPage = Page<Assembly> & { edit: boolean; editLabor: boolean };
export type Part = { quantity: string; material: Target | null; pack: string | null; child: Assembly | null };
export type Sample = { quantity: string; minutes: string };
export type Details = {
  item: Assembly; reason: string; occurredAt: string; rule: string; parts: Part[]; samples: Sample[];
  minutesPerUnit: string | null; appliesTo: Target | null;
};
export type History = { items: Assembly[]; beforeRevision: number | null };
export type Totals = {
  root: Assembly; quantity: string; totalMinutes: string;
  materials: { variant: Target; unit: string; quantity: string }[];
  services: { service: Assembly; quantity: string; minutesPerUnit: string; minutes: string }[];
};
export const title = (row: Assembly) => row.number + ' · ' + row.name + ' · Stand ' + row.revision;
export const materialName = (v: Target) => v.number + ' · ' + v.code + ' · ' + v.name;
export const partName = (part: Part) => part.child ? title(part.child) : materialName(part.material!);
