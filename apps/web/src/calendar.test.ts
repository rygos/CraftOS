import { describe, expect, it } from 'vitest';
import { dayInBerlin, shiftDay, timeLabel } from './calendar';

describe('Kalender in Betriebszeit', () => {
  it('ordnet einen Termin kurz nach Mitternacht dem lokalen Tag zu', () => {
    expect(dayInBerlin('2027-07-12T22:15:00Z')).toBe('2027-07-13');
    expect(dayInBerlin('2027-01-12T22:15:00Z')).toBe('2027-01-12');
  });

  it('zeigt die echte Zeitspanne über die Zeitumstellung und den Tageswechsel', () => {
    expect(timeLabel({ startUtc: '2027-03-28T00:30:00Z', endUtc: '2027-03-28T01:30:00Z' })).toBe('01:30–03:30');
    expect(timeLabel({ startUtc: '2027-03-28T21:30:00Z', endUtc: '2027-03-28T22:15:00Z' })).toBe('23:30–00:15 (+1 Tag)');
  });

  it.each([
    ['2027-03-20T08:00:00Z', '2027-03-20T09:00:00Z', '09:00–10:00'],
    ['2027-03-20T22:30:00Z', '2027-03-20T23:30:00Z', '23:30–00:30 (+1 Tag)'],
    ['2027-03-27T22:30:00Z', '2027-03-28T22:30:00Z', '23:30–00:30 (+2 Tage)'],
    ['2027-10-30T22:30:00Z', '2027-10-31T22:30:00Z', '00:30–23:30'],
  ])('zählt Berliner Datumswechsel von %s bis %s', (startUtc, endUtc, expected) => {
    expect(timeLabel({ startUtc, endUtc })).toBe(expected);
  });

  it('navigiert auch im Schaltjahr tageweise', () => {
    expect(shiftDay('2028-03-01', -1)).toBe('2028-02-29');
    expect(shiftDay('2027-12-30', 4)).toBe('2028-01-03');
  });
});
