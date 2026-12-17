import { expect, test } from 'vitest';
import { display, readQuotes } from './prices';

test('price lists preserve decimal text and identifiers when pasted from spreadsheets', () => {
  const input = '0017\tSTD\tKarton\t3\t12,3456\t0,01\r\n0021 | XL | Pack | 1 | 3.40 | 0';
  expect(readQuotes(input, 'EUR', '2026-07-01').map(line => [line.number, line.terms.amount, line.terms.discount]))
    .toEqual([['0017', '12.3456', '0.01'], ['0021', '3.40', '0']]);
  expect(display('0.00000000000001')).toBe('0,00000000000001');
});

test('rejects incomplete or unbounded imports before confirmation', () => {
  const line = '01 | STD | KG | 1 | 25 | 0';
  for (const value of ['', '01 | STD', line.replace(' 1 ', ' 0 '), line.replace(' 1 ', ' 2.5 '),
    line.replace(' 1 ', ' 1000001 '), Array(51).fill(line).join('\n')]) {
    expect(() => readQuotes(value, 'EUR', '2026-07-01')).toThrow();
  }
});
