export type Company = { id: string; name: string };
export type StaffAccess = { companies: Company[]; canEdit: boolean; canLink: boolean;
  canReadWorkModels?: boolean; canEditWorkModels?: boolean;
  canReadAbsences?: boolean; canEditAbsences?: boolean;
  canReadQualifications?: boolean; canEditQualifications?: boolean; canManageQualifications?: boolean;
};
type Team = { id: string; name: string; branchId: string | null };
export type Workplace = {
  branches: { id: string; code: string; name: string }[];
  teams: Team[];
  accounts: { membershipId: string; name: string }[];
};
export type Employee = {
  id: string; number: string; revision: number; name: string; job: string; active: boolean;
  branchId: string | null; teamId: string | null; membershipId: string | null; changedAt: string;
};
export type StaffPage = {
  workplace: Workplace; employees: Employee[]; next: string | null; activeCount: number; inactiveCount: number;
};
export type StaffFilter = { term: string; status: string };
export const allStaff: StaffFilter = { term: '', status: '' };

export function staffPath(company: string, filter = allStaff, after?: string) {
  const params = new URLSearchParams();
  if (filter.term.trim()) params.set('term', filter.term.trim());
  if (filter.status) params.set('active', filter.status);
  if (after) params.set('after', after);
  return '/personnel/companies/' + company + '/employees' + (params.size ? '?' + params : '');
}

export function eligibleTeams(teams: Team[], branch: string) {
  return teams.filter(team => !team.branchId || team.branchId === branch);
}

export function mergeStaff(previous: StaffPage, page: StaffPage): StaffPage {
  const list = new Map(previous.employees.map(item => [item.id, item]));
  for (const employee of page.employees) list.set(employee.id, employee);
  return { ...page, employees: [...list.values()] };
}

export function accountChange(original: string | null, selected: string, canLink: boolean) {
  const changeAccount = canLink && (original ?? '') !== selected;
  return { changeAccount, membershipId: changeAccount && selected ? selected : null };
}
