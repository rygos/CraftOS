import { describe, expect, it } from 'vitest';
import { accountChange, eligibleTeams, mergeStaff, staffPath, type Employee, type StaffPage } from './staff';

describe('Personalverzeichnis', () => {
  it('encodes the applied search, activity and cursor independently', () => {
    expect(staffPath('firma')).toBe('/personnel/companies/firma/employees');
    expect(staffPath('firma', { term: ' A&B ', status: 'false' }, 'next'))
      .toBe('/personnel/companies/firma/employees?term=A%26B&active=false&after=next');
  });

  it('retains only company-wide teams when no branch is selected', () => {
    const teams = [{ id: '1', name: 'West', branchId: 'w' }, { id: '2', name: 'Alle', branchId: null }];
    expect(eligibleTeams(teams, '')).toEqual([teams[1]]);
    expect(eligibleTeams(teams, 'w')).toEqual(teams);
    expect(eligibleTeams(teams, 'e')).toEqual([teams[1]]);
  });

  it('keeps hidden and unchanged accounts untouched, moves or detaches them explicitly', () => {
    const keep = { membershipId: null, changeAccount: false };
    expect(accountChange('a', 'b', false)).toEqual(keep);
    expect(accountChange('a', 'a', true)).toEqual(keep);
    expect(accountChange('a', 'b', true)).toEqual({ membershipId: 'b', changeAccount: true });
    expect(accountChange('a', '', true)).toEqual({ membershipId: null, changeAccount: true });
  });

  it('merges by stable id and keeps the newest totals and options', () => {
    const person: Employee = { id: '4', number: '001', revision: 1, name: 'Jo', job: 'Service', active: true,
      branchId: null, teamId: null, membershipId: null, changedAt: '2026-04-04T00:00:00Z' };
    const previous: StaffPage = { workplace: { branches: [], teams: [], accounts: [] },
      employees: [person], next: '4', activeCount: 2, inactiveCount: 0 };
    const more = { ...previous, next: null, employees: [{ ...person, revision: 2 }, { ...person, id: '5' }] };
    expect(mergeStaff(previous, more)).toEqual(more);
  });
});
