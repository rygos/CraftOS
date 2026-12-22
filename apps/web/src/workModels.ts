export const weekdays = {
  monday: 'Montag', tuesday: 'Dienstag', wednesday: 'Mittwoch', thursday: 'Donnerstag',
  friday: 'Freitag', saturday: 'Samstag', sunday: 'Sonntag',
};
export const credit = { creditWork: 'Arbeit', creditTravel: 'Fahrt', creditBreak: 'Pause' };

type Version = { id: string; revision: number; actorMembershipId: string; occurredAt: string };
type ModelDetails = {
  name: string; targets: Record<keyof typeof weekdays, number>; maximumShiftMinutes: number; minimumRestMinutes: number;
} & Record<keyof typeof credit, boolean>;
export type WorkModel = Version & { details: ModelDetails };
export type Assignment = Version & { revoked: boolean;
  details: { modelId: string; modelRevision: number; from: string; untilExclusive: string | null };
};
export type WorkModels = { models: WorkModel[]; assignments: Assignment[] };

export function latest<T extends Version>(history: T[]) {
  const current = new Map<string, T>();
  for (const row of history) if ((current.get(row.id)?.revision ?? 0) < row.revision) current.set(row.id, row);
  return [...current.values()];
}

export const modelKey = (model: WorkModel) => model.id + '/' + model.revision;
export const modelTitle = (model: WorkModel) => model.details.name + ' · Version ' + model.revision;
export const pin = (row: Assignment) => row.details.modelId + '/' + row.details.modelRevision;
export function assignmentLabel({ details }: Assignment) {
  const format = (day: string) => day.split('-').reverse().join('.');
  return 'Ab ' + format(details.from) + (details.untilExclusive
    ? ' bis ausschließlich ' + format(details.untilExclusive) : ' · ohne Enddatum');
}

export function modelDraft(data: FormData) {
  const value = (key: string) => data.get(key)?.toString().trim() ?? '';
  const minutes = (key: string, min: number, max: number) => {
    if (!value(key)) return;
    const n = Number(value(key));
    return Number.isInteger(n) && n >= min && n <= max ? n : undefined;
  };
  const targets = {} as ModelDetails['targets'];
  for (const key of Object.keys(weekdays) as (keyof typeof weekdays)[]) {
    const target = minutes(key, 0, 1440);
    if (target == null) return 'Bitte für alle sieben Tage ganze Minuten von 0 bis 1.440 angeben.';
    targets[key] = target;
  }
  const choices = {} as Pick<ModelDetails, keyof typeof credit>;
  for (const key of Object.keys(credit) as (keyof typeof credit)[]) {
    if (!['yes', 'no'].includes(value(key))) return 'Bitte jede Zeitart ausdrücklich auswählen.';
    choices[key] = value(key) === 'yes';
  }
  if (!Object.values(choices).some(Boolean)) return 'Mindestens eine Zeitart muss angerechnet werden.';
  const maximumShiftMinutes = minutes('maximumShiftMinutes', 1, 2147483647);
  const minimumRestMinutes = minutes('minimumRestMinutes', 1, 2147483647);
  if (!maximumShiftMinutes || !minimumRestMinutes) return 'Für beide Grenzen sind positive ganze Minuten erforderlich.';
  if (!value('name')) return 'Bitte einen Modellnamen eingeben.';
  return { name: value('name'), targets, ...choices, maximumShiftMinutes, minimumRestMinutes };
}
