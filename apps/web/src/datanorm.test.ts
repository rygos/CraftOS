import { describe, expect, it } from 'vitest';
import { eldanormExample, formats, matches, protocol, ratesFor, type ReviewItem } from './datanorm';

describe('Supplier catalog examples', () => {
  it('distinguishes XML from numbered price files', () => {
    expect(formats.bmecat.extension.test('KATALOG.XML')).toBe(true);
    expect(formats.bmecat.extension.test('KATALOG.xml.zip')).toBe(false);
    expect(formats.eldanorm.extension.test('ELDANORM.000')).toBe(false);
    expect(formats.eldanorm.extension.test('ELDANORM.001')).toBe(true);
  });

  it('preserves fixed widths, prices and the DOS end marker in the example', () => {
    const data = eldanormExample();
    expect(new TextEncoder().encode(data)).toHaveLength(521);
    const lines = data.split('\r\n');
    expect(lines.map(line => line[0])).toEqual(['V', 'K', 'A', 'B', '\x1a']);
    expect(lines.slice(0, 4).map(line => line.length)).toEqual([128, 128, 128, 128]);
    expect(lines[0].slice(124)).toBe('0196');
    expect(lines[2].slice(31, 46)).toBe(lines[3].slice(3, 18));
    expect(lines[3].slice(69, 88)).toBe('00000845EUR01012027');
  });
});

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
