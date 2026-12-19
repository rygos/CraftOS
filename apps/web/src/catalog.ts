import type { FormEvent } from 'react';
import type { ProtectedApi } from './SignInPanel';

export type CatalogControls = {
  api: ProtectedApi;
  busy: boolean;
  run: (action: () => Promise<void>, success: string, invalid?: string) => Promise<void>;
  file: (path: string) => Promise<Blob>;
  clear: () => void;
};
export type Rights = {
  trade: boolean;
  readAssemblies: boolean;
  edit: boolean; approve: boolean; readMedia: boolean; editMedia: boolean; readAssets: boolean; editAssets: boolean;
};
export type Page<T> = { items: T[]; next: string | null };
export type Entry = { id: string; number: string; name: string };
export type Product = Entry & { revision: number };
export type Products = Page<Product> & { rights: Rights };
export type Feature = { id: string; code: string; name: string; kind: 'text' | 'boolean' | 'decimal' };
export type Variant = { id: string; code: string; name: string; retired: boolean };
export type Target = Variant & { number: string };
export type Label = { id: string; barcode: string; qr: string; batch: string | null; serial: string | null };
export type ScanResult = { variant: Target; label: Label };
export type ProductView = {
  product: Product; manufacturer: Entry; makerNumber: string; group: Entry;
  features: { definition: Feature; value: string | null }[];
  suppliers: { supplier: string; number: string }[];
  variants: Variant[];
  links: { sourceId: string; kind: 'replacement' | 'alternative'; target: Target }[];
};
export type Media = { id: string; name: string; format: 'png' | 'pdf'; attribution: string; size: number };
export type Directory = { manufacturers: Page<Entry>; groups: Page<Entry> };
export type VariantContext = CatalogControls & { product: Product; variant: Variant; rights: Rights };

export const products = '/catalog/products';
export const variantPath = (variant: Variant) => '/catalog/variants/' + variant.id;
export const entryName = (entry: Entry) => entry.number + ' · ' + entry.name;
export const variantName = (v: Variant) => v.code + ' · ' + v.name + (v.retired ? ' · Ausgelaufen' : '');
export const identify = (api: ProtectedApi, number: string) =>
  api<ProductView>(products + '/find', 'POST', { kind: 'internal', number });

export function values(event: FormEvent<HTMLFormElement>) {
  event.preventDefault();
  const data = new FormData(event.currentTarget);
  return (key: string) => String(data.get(key) ?? '');
}

export function extended<T extends { id: string }>(current: Page<T>, more: Page<T>): Page<T> {
  const known = new Set(current.items.map(i => i.id));
  return { items: [...current.items, ...more.items.filter(i => !known.has(i.id))], next: more.next };
}

export function describeLot(label: { batch: string | null; serial: string | null }) {
  return [label.batch && 'Charge ' + label.batch, label.serial && 'Serie ' + label.serial].filter(Boolean).join(' · ');
}
