import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { AssemblySeriesSettings, assemblyCommit, assemblyIntent, assemblyFailureDisposition, validAssemblySeries, type AssemblySeriesView,
  type AssemblySeriesDraft, type AssemblySeriesPreview } from './AssemblySeriesSettings';

const owner: AssemblySeriesView = { kind: 'assembly', revision: 3, mode: 'automatic', pattern: 'BG/{NR}', digits: 6,
  next: 17, example: 'BG/000017', canChange: true };
const reader: AssemblySeriesView = { kind: 'assembly', revision: 3, mode: 'automatic', pattern: null,
  digits: null, next: null, example: null, canChange: false };
const draft: AssemblySeriesDraft = { mode: 'automatic', pattern: 'BG/{NR}', digits: '6', first: '', reason: 'Geschützter Bestand' };
const controls = { api: async () => { throw Error('Keine automatische Anfrage'); }, busy: false, run: async () => {}, back: () => {} };
const preview: AssemblySeriesPreview = { revision: 3, minimum: 22, next: 22, example: 'BG/000022', token: 'A'.repeat(64) };

test('only actual creator view exposes protected settings and no guessed proposal', () => {
  const unknown = renderToStaticMarkup(<AssemblySeriesSettings {...controls} />);
  expect(unknown).toContain('Ohne bestätigten aktuellen Stand');
  expect(unknown).not.toContain('Aktueller Modus');
  expect(unknown).not.toContain('<input');
  const readOnly = renderToStaticMarkup(<AssemblySeriesSettings {...controls} first={reader} />);
  expect(readOnly).toContain('Nur der Mandantenersteller');
  expect(readOnly).not.toContain('<input');
  expect(readOnly).not.toContain('Zählerstand');
  const actual = renderToStaticMarkup(<AssemblySeriesSettings {...controls} first={owner} />);
  expect(actual).toContain('Mandantenweit · Stücklisten, Leistungspakete und Leistungen');
  expect(actual).toContain('BG/000017');
  expect(actual).toContain('Vorschau reserviert keine Nummer');
  expect(actual).toMatch(/<button[^>]+disabled=""[^>]*>Baugruppennummernkreis speichern/);
  expect(actual).not.toContain('Historisch gesicherte Untergrenze');
});

test('preview request retains server floor when blank, exact revision and reason; rejects reset and malformed values', () => {
  const intent = assemblyIntent(owner, draft);
  expect(intent).toEqual({ revision: 3, mode: 'automatic', pattern: 'BG/{NR}', digits: 6, first: null,
    reason: 'Geschützter Bestand' });
  expect(assemblyIntent(reader, draft)).toBeUndefined();
  expect(assemblyIntent(undefined, draft)).toBeUndefined();
  for (const change of [{ first: '16' }, { first: '1e3' }, { first: '1000000000000' }, { digits: '13' },
    { digits: '1.2' }, { digits: '' }, { pattern: 'BG/{NR}{NR}' }, { pattern: '/{NR}' }, { pattern: 'BG/{NR}/ö' },
    { reason: ' ' }, { reason: 'x'.repeat(241) }])
    expect(assemblyIntent(owner, { ...draft, ...change })).toBeUndefined();
  expect(assemblyIntent(owner, { ...draft, first: '23' })?.first).toBe(23);
});

test('only matching current preview token can commit, including exact reason and requested first', () => {
  const intent = assemblyIntent(owner, draft)!;
  const plan = { input: JSON.stringify(intent), value: preview };
  expect(assemblyCommit(intent, plan)).toEqual({ ...intent, previewToken: preview.token });
  expect(assemblyCommit(intent, undefined)).toBeUndefined();
  for (const change of [{ reason: 'Andere Begründung' }, { first: '25' }, { mode: 'manual' as const }, { digits: '4' },
    { pattern: 'XY/{NR}' }])
    expect(assemblyCommit(assemblyIntent(owner, { ...draft, ...change }), plan)).toBeUndefined();
  expect(assemblyCommit(assemblyIntent({ ...owner, revision: 4 }, draft), plan)).toBeUndefined();
  for (const change of [{ revision: 2 }, { token: 'A'.repeat(63) }, { token: 'a'.repeat(64) }, { next: 21 },
    { next: 1000000000000, example: null }, { example: '/ungueltig' }])
    expect(assemblyCommit(intent, { ...plan, value: { ...preview, ...change } })).toBeUndefined();
});

test('automatic exhaustion cannot be committed, but manual mode preserves the exhausted floor', () => {
  const view = { ...owner, next: 1000000000000, example: null };
  const automatic = assemblyIntent(view, draft)!;
  const plan = { input: JSON.stringify(automatic), value: { ...preview, minimum: 1000000000000, next: 1000000000000, example: null } };
  expect(assemblyCommit(automatic, plan)).toBeUndefined();
  const manual = assemblyIntent(view, { ...draft, mode: 'manual' })!;
  expect(assemblyCommit(manual, { ...plan, input: JSON.stringify(manual) })?.previewToken).toBe(preview.token);
  expect(validAssemblySeries({ ...reader, next: 17 })).toBe(false);
  expect(validAssemblySeries({ ...owner, next: null })).toBe(false);
});

test('current server denial during read, preview or commit clears formerly protected view; stale failure does not', () => {
  for (const _operation of ['read', 'preview', 'commit']) {
    for (const status of [401, 403]) {
      expect(assemblyFailureDisposition(true, status)).toEqual({ clearOwner: true, reportGlobal: true });
      expect(assemblyFailureDisposition(false, status)).toEqual({ clearOwner: false, reportGlobal: true });
    }
  }
  expect(assemblyFailureDisposition(true, 409)).toEqual({ clearOwner: false, reportGlobal: true });
  expect(assemblyFailureDisposition(false, 409)).toEqual({ clearOwner: false, reportGlobal: false });
});
