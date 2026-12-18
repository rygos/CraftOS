import { describe, expect, it } from 'vitest';
import { matches, protocol, ratesFor, type ReviewItem } from './datanorm';

describe('DATANORM review', () => {
  it('only submits explicit rates for groups in the current file, including zero and no group', () => {
    const groups = [{ code: 'A', count: 2 }, { code: 'B', count: 1 }, { code: '', count: 1 }];
    const values = new Map([['A', '12,5'], ['B', ''], ['C', '8'], ['', '0']]);
    expect(ratesFor(groups, values)).toEqual([{ group: 'A', discount: '12.5' }, { group: '', discount: '0' }]);
  });

  it('finds both file and internal identifiers, descriptions and groups', () => {
    const row: ReviewItem = {
      article: { line: 9, number: '0001', makerNumber: 'M-V', name: 'Kugelhahn', unit: 'STK',
        quantity: 1, amount: '17', listPrice: true, discountGroup: 'B1', discount: '0' },
      productName: 'Ventil', internalNumber: 'V-15', productRevision: 3, priceRevision: 2,
      state: 'price', unitNet: '17'
    };
    for (const q of ['0001', 'm-v', ' V-15 ', 'b1', 'Ventil', 'HAHN']) expect(matches(row, q)).toBe(true);
    expect(matches(row, 'Rohr')).toBe(false);
  });

  it('exports line numbers and instructions without file data', () => {
    const output = protocol([{ line: 0, code: 'size' }, { line: 17, code: 'basis' }]);
    expect(output).toContain('Datei · Bitte eine Datei mit Inhalt bis 4 MiB auswählen.');
    expect(output).toContain('Zeile 17 · Währung oder Einheit weicht vom Artikelstamm ab.');
  });
});
