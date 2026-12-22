import { staffPath } from './staff';

export type QualificationType = { id: string; revision: number; name: string; active: boolean };
export type QualificationVersion = {
  id: string; revision: number; qualificationId: string; name: string; validFrom: string;
  validThrough: string; revoked: boolean; actorMembershipId: string; occurredAt: string;
};
export type QualificationFile = { types: QualificationType[]; history: QualificationVersion[] };

export function qualificationPath(company: string, employee?: string) {
  return employee ? staffPath(company) + '/' + employee + '/qualifications'
    : '/personnel/companies/' + company + '/qualification-types';
}

export function assignments(history: QualificationVersion[]) {
  const latest = new Map<string, QualificationVersion>();
  for (const row of history) {
    if ((latest.get(row.id)?.revision ?? 0) < row.revision) latest.set(row.id, row);
  }
  return [...latest.values()].filter(row => !row.revoked);
}

export function period(row: QualificationVersion) {
  const day = (value: string) => value.split('-').reverse().join('.');
  return day(row.validFrom) + ' bis ' + day(row.validThrough);
}
