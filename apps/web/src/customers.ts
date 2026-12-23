import type { ProtectedApi } from './SignInPanel';
import type { ActivityRights } from './sales';

export const customerKinds = { private: 'Privatkunde', business: 'Geschäftskunde', prospect: 'Interessent' };
export type CustomerKind = keyof typeof customerKinds;
export type Customer = {
  id: string; number: string; kind: CustomerKind; name: string; revision: number; archived: boolean;
};
export type Contact = { id: string; name: string; email: string | null; phone: string | null; revision: number };
export type PropertyRights = { read: boolean; edit: boolean; readRelations: boolean; editRelations: boolean };
export type CustomerRights = {
  activity: ActivityRights;
  editCustomers: boolean; readContacts: boolean; editContacts: boolean;
  readAddresses: boolean; editAddresses: boolean; properties: PropertyRights;
};
export type CustomerDetail = { customer: Customer; contacts?: Contact[]; rights: CustomerRights; canConsolidate: boolean; numberImmutable?: boolean; mergedInto?: Customer };
export type CustomerPage = { items: Customer[]; next: string | null; rights: CustomerRights };
export type ContactPage = { items: Contact[]; next: string | null };
export type CrmControls = {
  readonly api: ProtectedApi;
  readonly busy: boolean;
  readonly run: (action: () => Promise<void>, success: string, invalid?: string) => Promise<void>;
};
