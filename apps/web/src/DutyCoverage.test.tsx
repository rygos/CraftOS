import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { DutyCoverage, dutyInterval } from './DutyCoverage';

test('restricted or older responses never imply a gap or full coverage', () => {
  for (const gaps of [null, undefined]) {
    const display = renderToStaticMarkup(<DutyCoverage gaps={gaps} />);
    expect(display).toContain('Abdeckung unbekannt');
    expect(display).not.toMatch(/Unbesetzt|Lückenlos/);
  }
});

test('distinguishes the two occurrences of 02:30 during the Berlin clock change', () => {
  const range = dutyInterval({ startUtc: '2031-10-26T00:30:00Z', endUtc: '2031-10-26T01:30:00Z' });
  expect(range).toContain('02:30 GMT+2');
  expect(range).toContain('02:30 GMT+1');
});
