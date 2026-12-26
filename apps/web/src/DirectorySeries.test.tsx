import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { DirectorySeries, ImportNumbers, loadNumbers, NumberInput, type CatalogNumbers, type Series } from './DirectorySeries';
import type { ProtectedApi } from './SignInPanel';

const automatic: Series = { kind: 'product', revision: 1, mode: 'automatic', pattern: 'A-{NR}', digits: 4,
  next: 24, example: 'A-0024', canChange: false };
const numbers: CatalogNumbers = {
  product: automatic,
  manufacturer: { ...automatic, kind: 'manufacturer', revision: 0, mode: 'manual', next: 1, example: null },
  group: { ...automatic, kind: 'group', next: 1000000000000, example: null }
};
const controls = { api: async () => { throw Error('Unexpected request'); }, run: async () => {},
  busy: false, back: () => {} };

test('only the manual editor presents an editable required internal key', () => {
  const view = (state: Series) => renderToStaticMarkup(<NumberInput state={state} label="Interne Artikelnummer" />);
  expect(view(numbers.manufacturer)).toContain('name="number"');
  expect(view(numbers.manufacturer)).toContain('required=""');
  expect(view(numbers.product)).toContain('A-0024');
  expect(view(numbers.product)).not.toContain('<input');
  expect(view(numbers.group)).toContain('erschöpft');
  expect(view(numbers.group)).not.toContain('<input');
});

test('read-only catalog settings reveal no configuration controls, reasons or made-up numbers', () => {
  const html = renderToStaticMarkup(<DirectorySeries {...controls} numbers={numbers} />);
  expect(html).toContain('Mandantenweit');
  expect(html).toContain('Herstellerkürzel');
  expect(html).toContain('Gruppenkürzel');
  expect(html).toContain('A-0024');
  expect(html).toContain('Erschöpft');
  expect(html).not.toContain('einstellen');
  expect(html).not.toContain('1000000000000');
  expect(html).not.toContain('<input');
});

test('an import distinguishes the planned and committed floor, including exhaustion', () => {
  const rows = [{ kind: 'product', revision: 3, currentNext: 24, proposedNext: 1000000000000 }] as const;
  const render = (committed: boolean) => renderToStaticMarkup(<ImportNumbers rows={[...rows]} committed={committed} />);
  expect(render(false)).toContain('Geplante Zähler');
  expect(render(true)).toContain('Zähler bei der Übernahme');
  expect(render(true)).toContain('Artikelnummer · Stand 3');
  expect(render(true)).toContain('Erschöpft');
  expect(render(true)).not.toContain('1000000000000');
});

test('loading a partial or untrusted series response never falls back to manual entry', async () => {
  const { manufacturer, group, product } = numbers;
  const load = (response: unknown) => loadNumbers((async (path: string) => {
    expect(path).toBe('/catalog/number-series');
    return response;
  }) as ProtectedApi);
  await expect(load([manufacturer, group, product])).resolves.toEqual(numbers);
  for (const bad of [null, [], [manufacturer, group], [group, group, product], [manufacturer, group, null],
    ...[{ mode: 'unknown' }, { revision: 0 }, { next: -1 }, { next: 1000000000001 }, { digits: 0 },
      { example: null }, { pattern: 'A-' }, { canChange: 'yes' }].map(override => [manufacturer, group, { ...product, ...override }])]) {
    await expect(load(bad)).rejects.toBe(503);
  }
});
