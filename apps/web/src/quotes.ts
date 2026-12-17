import type { QuoteState } from './approvals';
import type { Assembly } from './assemblies';
import type { RecordSummary } from './calculations';
import type { Page } from './catalog';
import type { Forms, TemplateCompany } from './templates';
import { decimal } from './prices';

export const quotePath = '/sales/quotes';
export const labels = {
  fixed: 'Pflichtposition', alternative: 'Alternative', optional: 'Optional', demand: 'Auf Bedarf'
};
export type Rights = { compose: boolean; print: boolean; assemblies: boolean; estimates: boolean; release: boolean; proof: boolean; orders: boolean; gaeb?: boolean };
export type QuoteRow = {
  id: string; revision: number; state: QuoteState; acceptedRevision?: number; title: string; issued: string; validUntil: string; currency: string;
};
export type QuoteList = Page<QuoteRow> & { rights: Rights };
export type History = {
  current: number; canRevise: boolean; acceptedRevision: number | null; canFollowUp: boolean; next: number | null;
  items: { revision: number; reason: string | null; title: string; validUntil: string;
    actorId: string; occurredAt: string }[];
};
export type Layout = {
  color: string; formId: string; edition: number;
  title: string; brand: string; logo: string | null; recipient: string; introduction: string; company: string; header: string;
};
export type QuoteItem = {
  estimateId: string | null;
  id: string; name: string; englishName: string | null; selected: boolean; kind: keyof typeof labels;
  group: string | null; quantity: string; unit: string; unitNet: string; net: string; package: string | null;
  assembly: { number: string; revision: number; components: { name: string; quantity: string; unit: string }[] } | null;
};
export type Variant = {
  id: string; name: string; englishName: string | null; net: string; items: QuoteItem[]; packages: { name: string; net: string }[];
};
export type Quote = {
  id: string; revision: number; state: QuoteState; acceptedRevision?: number; companyId: string; customer: { id: string; number: string; name: string };
  issued: string; validUntil: string; currency: string; german: Layout; english: Layout | null;
  variants: Variant[]; actorId: string; occurredAt: string;
};
export type Preview = { variantId: string; items: QuoteItem[]; net: string; packages: { name: string; net: string }[] };
export type Resources = {
  company: TemplateCompany; forms: Forms; estimates: Page<RecordSummary> | null; assemblies: Page<Assembly> | null;
};
export type Line = {
  id: string; kind: keyof typeof labels; source: 'manual' | 'assembly' | 'estimate';
  name: string; englishName: string; included: boolean; group: string; quantity: string; unit: string;
  price: string; reference: string; package: string; englishPackage: string;
};
export type Edition = { id: string; name: string; englishName: string; items: Line[] };
export function newLine(): Line {
  return { id: crypto.randomUUID(), kind: 'fixed', source: 'manual', name: '', englishName: '', included: true,
    group: '', quantity: '1', unit: 'Stk', price: '', reference: '', package: '', englishPackage: '' };
}
export function newEdition(): Edition {
  return { id: crypto.randomUUID(), name: '', englishName: '', items: [newLine()] };
}
export function quoteItems(variant: Edition, resources: Resources, english: boolean) {
  return {
    name: variant.name, englishName: english ? variant.englishName : null,
    items: variant.items.map(line => {
      const row = {
        kind: line.kind, selected: line.kind === 'fixed' || line.included,
        group: line.kind === 'alternative' ? line.group.trim() : null, englishName: english ? line.englishName : null,
        package: line.package.trim() || null, englishPackage: english && line.package.trim() ? line.englishPackage : null
      };
      if (line.source === 'estimate') return { ...row, estimateId: line.reference };
      const amount = { quantity: decimal(line.quantity), unitNet: decimal(line.price) };
      if (line.source === 'assembly') {
        const assembly = resources.assemblies?.items.find(i => i.editionId === line.reference);
        if (!assembly) throw 409;
        return { ...row, ...amount, assembly: { assemblyId: assembly.id, editionId: assembly.editionId } };
      }
      return { ...row, ...amount, name: line.name, unit: line.unit };
    })
  };
}
