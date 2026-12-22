import type { CalendarLabel } from './calendar';

export type WorkWindow = { day: string; at: string; minutes: number };
export type ResourceAccess = { companies: CalendarLabel[]; canBook: boolean; canManage: boolean };
export const kinds = { vehicle: 'Fahrzeug', tool: 'Werkzeug', other: 'Sonstiges' };
export type ResourceKind = keyof typeof kinds;
export const dutyLabels = { standby: 'Bereitschaft', emergency: 'Notdienst' };
export type DutyType = keyof typeof dutyLabels;
export type DutyGap = { startUtc: string; endUtc: string };
export type Resource = CalendarLabel & {
  revision: number; owner: CalendarLabel; capacity: number; used: number; free: number;
  kind: ResourceKind; sharedWith: string[];
};
export type Worker = CalendarLabel & {
  number: string; job: string; teamId: string | null; free: boolean;
};
export type Reservation = {
  id: string; title: string; startUtc: string; endUtc: string; lead: string; team: string | null; items: string[];
  dutyType?: DutyType; qualificationReview?: boolean; availabilityReview?: boolean;
};
export type ResourcePage = {
  window: WorkWindow; branches: CalendarLabel[]; teams: CalendarLabel[];
  people: Worker[]; resources: Resource[]; reservations: Reservation[];
  qualificationTypes?: CalendarLabel[];
  dutyGaps?: (Record<DutyType, DutyGap[]> & { uncertain?: DutyType[] }) | null;
};
export type ResourceContext = { access: ResourceAccess; page: ResourcePage; company: CalendarLabel };
export type Requirements = {
  teamId: string | null; requiredJob: string | null;
  dutyType?: DutyType; requiredQualificationId?: string;
  weather: { dry: boolean; minTemperature: number; maxWind: number } | null;
  items: { resourceId: string; quantity: number }[];
};
export type WorkRequest = { employeeId: string; branchId: string | null; requirements: Requirements };
export type Proposal = { window: WorkWindow; conflict: keyof typeof reasons | null; weather: keyof typeof weather };
export type Suggestions = { suggestions: Proposal[]; excluded: Proposal[] };
export const reasons = {
  qualification: 'Pflichtqualifikation nicht durchgehend erfüllt',
  job: 'Tätigkeit passt nicht', capacity: 'Kapazität reicht nicht', person: 'Personal belegt',
  weather: 'Wetterbedingungen nicht erfüllt'
};
export const weather = {
  independent: 'Wetterunabhängig', suitable: 'Wetter passend', unsuitable: 'Wetter ungeeignet',
  unknown: 'Wetter unbekannt'
};
export const resourcePath = (company: string) => '/scheduling/companies/' + company + '/resources';
export function capacityPath(company: string, window?: WorkWindow) {
  return resourcePath(company) + (!window ? '' : '?' + new URLSearchParams({
    day: window.day, at: window.at, minutes: String(window.minutes)
  }));
}

export function shownResources(items: Resource[], term: string) {
  const match = term.trim().toLocaleLowerCase('de');
  return items.filter(item => [item.name, item.owner.name, kinds[item.kind]]
    .some(field => field.toLocaleLowerCase('de').includes(match)));
}

export function selectedItems(items: Resource[], amounts: Record<string, string>) {
  return items.flatMap(item => {
    const quantity = Number(amounts[item.id]);
    return quantity > 0 ? [{ resourceId: item.id, quantity }] : [];
  });
}

export function flipShare(current: string[], id: string) {
  return current.includes(id) ? current.filter(value => value !== id) : [...current, id];
}
