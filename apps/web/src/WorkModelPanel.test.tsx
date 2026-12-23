import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { WorkModelFields, WorkModelPanel } from './WorkModelPanel';
import { assignmentLabel, latest, modelDraft, weekdays, type Assignment, type WorkModel } from './workModels';

const audit = { actorMembershipId: 'synthetisch', occurredAt: '2027-01-04T08:00:00Z' };
const model: WorkModel = { ...audit, id: 'modell', revision: 1, details: {
  name: 'Beispiel', creditWork: true, creditTravel: true, creditBreak: false,
  maximumShiftMinutes: 110, minimumRestMinutes: 600,
  targets: { monday: 110, tuesday: 120, wednesday: 130, thursday: 140, friday: 150, saturday: 0, sunday: 0 },
} };
const connection: Assignment = { ...audit, id: 'eintrag', revision: 1, revoked: false,
  details: { modelId: 'modell', modelRevision: 1, from: '2027-01-04', untilExclusive: '2027-01-11' } };
const props = { company: 'Testwerk', busy: false, back: () => {}, reload: () => {}, save: () => {} };

test('the weekly editor has no implied credit flags, daily amounts or limits', () => {
  const html = renderToStaticMarkup(<WorkModelFields busy={false} />);
  for (const [day, name] of Object.entries(weekdays)) {
    expect(html).toContain(name);
    expect(html).toContain('name="' + day + '"');
  }
  expect(html.match(/<select /g)).toHaveLength(3);
  expect(html).not.toContain('value="0"');
  expect(html).toContain('Höchstzeit je Schicht');
  expect(html.match(/<button[^>]+type="button"[^>]+aria-label="Hilfe:/g)).toHaveLength(3);
  expect(html).not.toContain('type="submit"');
  const form = new FormData();
  for (const [field, value] of Object.entries(model.details)) {
    if (field !== 'targets') form.set(field, typeof value === 'boolean' ? value ? 'yes' : 'no' : String(value));
  }
  for (const [day, amount] of Object.entries(model.details.targets)) form.set(day, String(amount));
  expect(modelDraft(form)).toEqual(model.details);
  form.set('sunday', '');
  expect(modelDraft(form)).toContain('sieben Tage');
  form.set('sunday', '0');
  form.delete('creditBreak');
  expect(modelDraft(form)).toContain('ausdrücklich');
  for (const kind of ['creditWork', 'creditTravel', 'creditBreak']) form.set(kind, 'no');
  expect(modelDraft(form)).toContain('Mindestens');
});

test('a later profile is separate from an earlier pinned assignment', () => {
  const next = { ...model, revision: 2, details: { ...model.details, name: 'Nachfolge' } };
  const data = { models: [next, model], assignments: [connection] };
  expect(latest(data.models)).toEqual([next]);
  expect(assignmentLabel(connection)).toContain('bis ausschließlich 11.01.2027');
  const employee = { name: 'Beispiel', number: 'P1', id: 'id', revision: 1, active: true,
    branchId: null, teamId: null, membershipId: null, job: 'Probe', changedAt: audit.occurredAt };
  const text = renderToStaticMarkup(<WorkModelPanel {...props} employee={employee} data={data} editable={false} />);
  expect(text).toContain('Beispiel · Version 1');
  expect(text).not.toContain('Nachfolge');
  expect(text).not.toMatch(/Korrigieren|Widerrufen|zuordnen/);
  const revoked = { ...connection, revision: 2, revoked: true };
  const history = renderToStaticMarkup(<WorkModelPanel {...props} employee={employee}
    data={{ ...data, assignments: [revoked, connection] }} editable />);
  expect(history).toContain('Historie (2)');
  expect(history).toContain('Widerrufen');
  expect(history).not.toContain('Korrigieren');
});

test('the model configuration is read-only without the extra edit capability', () => {
  const data = { models: [model], assignments: [] };
  const view = renderToStaticMarkup(<WorkModelPanel {...props} data={data} editable={false} />);
  expect(view).toContain('So 0');
  expect(view).not.toMatch(/Neue Version|Wochenmodell anlegen/);
  const editor = renderToStaticMarkup(<WorkModelPanel {...props} data={data} editable />);
  expect(editor).toContain('Neue Version');
  expect(editor).toContain('Wochenmodell anlegen');
});
