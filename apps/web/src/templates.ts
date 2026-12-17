import type { Page } from './catalog';

export const colors = { teal: 'Petrol', blue: 'Blau', brick: 'Ziegelrot', graphite: 'Graphit' };
export const fieldAccess = {
  released: 'Freigegeben', restricted: 'Nur mit zusätzlichem Feldrecht', blocked: 'Für Ausgaben gesperrt'
};
export type TemplateCompany = { id: string; name: string };
export type CompanyMatches = Page<TemplateCompany>;
export type FormInfo = { id: string; edition: number; name: string; color: keyof typeof colors;
  brand: string; available: boolean };
export type Details = FormInfo & { logo: string | null; body: string; needsMessage: boolean; letterheadId: string };
export type FieldOption = { code: string; label: string; value: string; edition: number; access: keyof typeof fieldAccess };
export type Forms = Page<FormInfo> & { enabled: boolean; manage: boolean; print: boolean;
  headers: { id: string; lines: string }[]; fields: FieldOption[] };
export const formsPath = (company: TemplateCompany) => '/documents/companies/' + company.id + '/templates';
export const starter = 'Guten Tag,\n\n{{text}}\n\nMit freundlichen Grüßen\n{{firma}}';
