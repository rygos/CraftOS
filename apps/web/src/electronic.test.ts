import { expect, test } from 'vitest';
import { describeQuantity, fileName, incomingFormat, priceBase, searchInbox, showRate, type IncomingRow } from './electronic';

const one: IncomingRow = { id: '1', format: 'ubl', number: 'W-12', seller: 'Kühltechnik', status: 'checked',
  reason: 'complete', payable: '123.45', receivedAt: '2026-02-07', transferred: true };
const held: IncomingRow = { ...one, id: '2', format: 'zugferd', number: null, seller: null, status: 'rejected',
  reason: 'amount', payable: null, transferred: false };

test('offers only the bounded invoice types regardless of browser MIME reporting', () => {
  expect(incomingFormat({ name: 'Faktura.XML', size: 524288 })).toBe('ubl');
  expect(incomingFormat({ name: 'Rechnung.pdf', size: 4194304 })).toBe('zugferd');
  for (const [name, size] of [['leer.xml', 7], ['rechnung.xml', 524289], ['beleg.PDF', 4194305],
    ['rechnung.xml.txt', 42], ['pdf', 33]] as const) expect(incomingFormat({ name, size })).toBeUndefined();
});

test('combines review status, reason, seller and format without showing rejected data as a purchase', () => {
  const rows = [one, held];
  expect(searchInbox(rows, '  KÜHL  ', '')).toEqual([one]);
  expect(searchInbox(rows, 'zugferd', 'rejected')).toEqual([held]);
  expect(searchInbox(rows, 'Zahlbetrag', 'transferred')).toEqual([]);
  expect(searchInbox(rows, 'W-1', 'transferred')).toEqual([one]);
  expect(searchInbox(rows, 'Zahlbetrag', '')).toEqual([held]);
});

test('uses a neutral extension for rejected documents and a local identifier for all downloads', () => {
  expect(fileName({ id: 'ab-cd', format: 'zugferd', inspection: held })).toBe('Eingang-abcd.bin');
  expect(fileName({ id: '12', format: 'zugferd', inspection: one })).toBe('Eingang-12.pdf');
  expect(fileName({ id: '34', format: 'ubl', inspection: one })).toBe('Eingang-34.xml');
});

test('translates units and rate codes without rounding fractional base prices', () => {
  expect(describeQuantity('0.125', 'MTR')).toBe('0,125 m');
  expect(describeQuantity('3', 'C62')).toBe('3 Stück');
  expect(describeQuantity('1.00', 'MON')).toBe('1,00 Monat');
  expect(priceBase('1234.12561')).toBe('1.234,12561 EUR');
  expect(priceBase('2')).toBe('2,00 EUR');
  expect(showRate('AE', '0')).toBe('Empfänger schuldet Steuer');
  expect(showRate('E', '0')).toBe('Steuerfrei');
  expect(showRate('S', '19')).toBe('19 %');
});
