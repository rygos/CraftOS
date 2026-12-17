import { expect, test } from 'vitest';
import { acceptedParts, deadline, photoFor, photoSize, remaining, warrantyItems, type Handover,
  type Part, type Warranty } from './inspections';
import type { DocumentEntry } from './documents';
import type { WorkPackage } from './projects';

const trace = { actorId: 'u', occurredAt: '2026-03-01T10:00:00Z' };
const part: Part = { packageId: 'p', siteId: 'l', site: 'Lager', trade: 'Holzbau', title: 'Treppe',
  originalId: 'one', originalDate: '2026-02-01' };
const partial: Handover = { ...trace, date: part.originalDate, id: 'one', kind: 'partial',
  parts: [part], reservations: 'Kante prüfen', scope: 'Treppe' };
const term: Warranty = { ...trace, packageId: 'p', handoverId: 'one', basis: 'acceptance',
  reference: 'V1', start: '2026-02-01', end: '2029-01-31', reason: 'Grundlage geklärt' };

test('a later final handover never duplicates accepted parts or assigns their warranty to other packages', () => {
  const other = { ...part, packageId: 'q', originalId: 'two', originalDate: '2026-03-01' };
  const final: Handover = { ...partial, kind: 'final', id: 'two', date: other.originalDate, parts: [part, other] };
  expect(acceptedParts([partial, final])).toEqual([part, other]);
  const rows = [{ id: 'p', done: true }, { id: 'q', done: true }, { id: 'r', done: false }] as WorkPackage[];
  expect(remaining(rows, [partial])).toEqual([rows[1]]);
  expect(remaining(rows, [partial, final])).toHaveLength(0);
  expect(warrantyItems([term], other)).toHaveLength(0);
  expect(warrantyItems([term, { ...term, handoverId: 'two' }], part)).toEqual([term]);
});

test('missing grounds and a new review both leave the current deadline open without removing earlier entries', () => {
  const review: Warranty = { ...term, basis: 'review', start: null, end: null, reason: 'Nachtrag prüfen' };
  const rows = warrantyItems([term, review], part);
  expect(rows).toEqual([term, review]);
  expect(deadline(rows.at(-1), '2028-04-04')).toEqual(deadline(undefined, '2028-04-04'));
  expect(deadline(term, '2026-01-31').text).toBe('Vorgemerkt');
  expect(deadline(term, '2026-02-01').text).toBe('Laufzeit aktiv');
  expect(deadline(term, '2029-01-31').text).toBe('Endet heute');
  expect(deadline(term, '2029-02-01').text).toBe('Enddatum verstrichen');
});

test('evidence picker includes only ready team PNGs for this particular site and project', () => {
  const select = photoFor('l', 'a');
  const doc = { links: { projectId: 'a', propertyId: 'l' }, file: { state: 'ready', format: 'png' },
    team: true, incoming: false } as DocumentEntry;
  expect(select(doc)).toBe(true);
  for (const change of [{ team: false }, { incoming: true }, { file: { ...doc.file, state: 'pending' } },
    { file: { ...doc.file, format: 'pdf' } }, { links: { ...doc.links, propertyId: 'x' } },
    { links: { ...doc.links, projectId: 'x' } }, { links: { ...doc.links, equipmentId: 'e' } }]) {
    expect(select({ ...doc, ...change } as DocumentEntry)).toBe(false);
  }
});

test('phone image copies preserve orientation and aspect ratio without upscaling small inputs', () => {
  expect(photoSize(80, 120)).toEqual({ width: 80, height: 120 });
  expect(photoSize(4000, 2000)).toEqual({ width: 1200, height: 600 });
  expect(photoSize(2000, 4000)).toEqual({ width: 600, height: 1200 });
  expect(photoSize(10000, 5000)).toEqual({ width: 1200, height: 600 });
  expect(() => photoSize(0, 999)).toThrow();
  expect(() => photoSize(8000, 8000)).toThrow();
});
