import { describe, expect, it } from 'vitest';
import { currentOffers, type Answer, type Snapshot } from './inquiries';

const checkedAt = '2026-12-19T13:00:00Z';
const offer = {
  asOf: checkedAt, expiresAt: '2026-12-19T13:02:00Z', pack: 'MTR', priceQuantity: 1, baseQuantity: '1',
  netPrice: '3.25', unitNet: '3.25', totalNet: '39.00', available: '25', complete: true,
};
function answer(id: string, value: Answer['offer'], problem: Answer['problem'] = null): Answer {
  return { requestId: id, supplier: { id, name: id, number: id, article: 'A', source: 'test' }, offer: value, problem };
}
const snapshot: Snapshot = {
  started: 100, monotonic: 50,
  comparison: { checkedAt, quantity: '12', unit: 'MTR', currency: 'EUR', answers: [
    answer('1', { ...offer, complete: false, totalNet: '24.00', available: '8' }),
    answer('2', { ...offer, totalNet: '105.00' }),
    answer('3', { ...offer, expiresAt: '2026-12-19T13:01:00Z' }),
    answer('4', null, 'timeout'),
  ] },
};

describe('Lieferantenvergleich', () => {
  it('vergleicht nur vollständige Angebote und lässt Ausfälle separat stehen', () => {
    const result = currentOffers(snapshot, 150, 100);
    expect(result.cheapest).toBe('39.00');
    expect(result.count).toBe(2);
    expect(result.answers[3].problem).toBe('timeout');
  });
  it('entfernt Preis und Bestand jedes abgelaufenen Angebots einzeln', () => {
    const result = currentOffers(snapshot, 60100, 50);
    expect(result.cheapest).toBe('105.00');
    expect(result.answers[2]).toMatchObject({ problem: 'expired', offer: null });
    expect(result.answers[0].offer?.available).toBe('8');
  });
  it('berücksichtigt den Start der Anfrage und übersteht Uhrkorrektur und Ruhemodus', () => {
    for (const [clock, monotonic] of [[120100, 50], [10, 120050]]) {
      const result = currentOffers(snapshot, clock, monotonic);
      expect(result.cheapest).toBeNull();
      expect(result.answers.every(row => !row.offer)).toBe(true);
    }
  });
});
