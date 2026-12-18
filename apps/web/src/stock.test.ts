import { expect, test } from 'vitest';
import { decimalText, sources, unchanged } from './stock';
import type { ProtectedApi } from './SignInPanel';

test('a change to either the balance or the policy prevents a mixed snapshot', () => {
  const limits = { revision: 3, enabled: true, reason: 'Neu', recordedAt: '2026-04-04T00:00:00Z',
    minimum: '5', reorder: '10', target: '30' };
  const history = { balance: { sequence: 12, limits } };
  expect(unchanged({ sequence: 12, policy: 3 }, history)).toBe(true);
  expect(unchanged({ sequence: 12, policy: 2 }, history)).toBe(false);
  expect(unchanged({ sequence: 11, policy: 3 }, history)).toBe(false);
  expect(decimalText('999999999.999999')).toBe('999999999,999999');
});

test('sourcing follows supplier pages and keeps the selected variant and supplier-specific item number', async () => {
  const paths: string[] = [];
  const api: ProtectedApi = async <T>(path: string) => {
    paths.push(path);
    const data: unknown = path === '/catalog/products/P'
      ? { variants: [{ id: 'A', retired: false }, { id: 'B', retired: true }],
          suppliers: [{ supplier: 'GH', number: '0017' }, { supplier: 'AB', number: '220' }] }
      : path.endsWith('?after=2')
        ? { items: [{ id: '3', number: 'GH', name: 'Küste', active: true }], next: '3' }
        : { items: [{ id: '1', number: 'AB', name: 'Werk', active: false },
            { id: '2', number: 'GH2', name: 'Küste', active: true }], next: '2' };
    return data as T;
  };
  expect(await sources(api, { productId: 'P', variantId: 'A' }))
    .toEqual([{ id: '3', name: 'Küste', number: 'GH', item: '0017' }]);
  expect(paths).toEqual(['/catalog/products/P', '/purchasing/suppliers', '/purchasing/suppliers?after=2']);
  expect(await sources(api, { productId: 'P', variantId: 'B' })).toEqual([]);
  expect(paths).toHaveLength(4);
});
