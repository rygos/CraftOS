import { expect, test } from 'vitest';
import { point, signatureRequest, type Publication, type PublishedVariant } from './approvals';

const selected: PublishedVariant = {
  id: 'B', name: 'Zweite Wahl', net: '190.00', items: [], packages: [], declaration: 'Ich wähle B.'
};
const publication: Publication = {
  releaseId: 'published', digest: 'stamp', accepted: false,
  offer: {
    id: 'offer', revision: 3, currency: 'EUR', language: 'de', issued: '2026-01-03', validUntil: '2026-02-01',
    title: 'Ausbau', company: 'West', header: '', brand: '', logo: null, recipient: 'Hof', introduction: '',
    variants: [{ ...selected, id: 'A', net: '185.00' }, selected]
  }
};

test('maps drawing positions to the same bounds on desktop and handheld', () => {
  const box = { width: 240, height: 75, top: 50, left: 15 };
  expect(point(135, 87.5, box)).toEqual({ x: 320, y: 100 });
  expect(point(-10, 250, box)).toEqual({ x: 0, y: 200 });
  expect(point(999, 13, box)).toEqual({ x: 640, y: 0 });
  expect(point(320, 100, { width: 640, height: 200, top: 0, left: 0 })).toEqual({ x: 320, y: 100 });
});

test('sends exact terms for one selected variant without replacing confirmation with a drawing', () => {
  expect(signatureRequest(publication, selected, '  A. West ', true, [])).toEqual({
    quoteId: 'offer', revision: 3, digest: 'stamp', currency: 'EUR', net: '190.00', variantId: 'B',
    signedName: 'A. West', confirmed: true, ink: null
  });
  const ink = [[{ x: 18, y: 50 }, { x: 19, y: 45 }]];
  expect(signatureRequest(publication, selected, 'A.', false, ink)).toMatchObject({ ink, confirmed: false });
});
