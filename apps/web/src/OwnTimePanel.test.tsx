import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { OwnTimeEditor } from './OwnTimeEditor';
import { OwnTimePanel } from './OwnTimePanel';

const company = { id: 'firma', name: 'Testwerk' };
const companies = { items: [company], next: null };
const controls = { busy: false, api: async () => { throw Error('Keine automatische Anfrage'); },
  clear: () => {}, run: async () => {} };

test('a read-only page offers only the existing records', () => {
  const first = { canRecord: false, next: null,
    items: [{ id: 'sheet', start: '2026-10-25T00:30:00Z', end: '2026-10-25T01:30:00Z' }] };
  const page = renderToStaticMarkup(<OwnTimePanel {...controls} companies={companies} first={first} />);
  expect(page).toContain('02:30 UTC+02:00');
  expect(page).toContain('02:30 UTC+01:00');
  expect(page).toContain('Öffnen');
  expect(page).not.toContain('Zeit erfassen');
  expect(page).not.toContain('Hilfe:');
});

test('the editor only asks for the three kinds of time and dates in Berlin', () => {
  const first = { canRecord: true, items: [], next: null };
  const page = renderToStaticMarkup(<OwnTimePanel {...controls} companies={companies} first={first} />);
  expect(page).toContain('Zeit erfassen');
  expect(page).toContain('Noch keine eigenen Zeiten erfasst.');
  const form = renderToStaticMarkup(<OwnTimeEditor {...controls} company={company} back={() => {}} saved={() => {}} />);
  expect(form).toContain('Ortszeit Berlin');
  expect(form).toContain('Hilfe: Berliner Datum und Zeitumstellung');
  expect(form).toContain('Hilfe: Zeitarten und Lücken');
  expect(form).toContain('ohne Projektzuordnung oder Freigabe');
  expect(form).not.toContain('Hilfe: Arbeit direkt zuordnen');
  for (const kind of ['Arbeit', 'Fahrt', 'Pause']) expect(form).toContain('>' + kind + '</option>');
  expect(form).not.toMatch(/Person|Mitarbeiter|Auftrag|Mitgliedschaft/);
});
