import { describe, expect, it } from 'vitest';
import { assignments, period, qualificationPath, type QualificationVersion } from './qualifications';

const original: QualificationVersion = {
  id: 'one', qualificationId: 'kind', revision: 1, name: 'Montage', validFrom: '2031-03-30',
  validThrough: '2031-10-26', revoked: false, actorMembershipId: 'member', occurredAt: '2031-03-01T20:00Z'
};

describe('Qualifikationen', () => {
  it('keeps the personnel path tied to both employee and company', () => {
    expect(qualificationPath('A')).toBe('/personnel/companies/A/qualification-types');
    expect(qualificationPath('B', 'E')).toBe('/personnel/companies/B/employees/E/qualifications');
  });

  it('resolves the latest version of each assignment before hiding revoked entries', () => {
    const correction = { ...original, validFrom: '2031-04-01', revision: 2 };
    const second = { ...original, id: 'two' };
    expect(assignments([correction, original, second])).toEqual([correction, second]);
    expect(assignments([correction, { ...correction, revision: 3, revoked: true }, second, original])).toEqual([second]);
  });

  it('shows inclusive calendar dates without a client time zone shift', () => {
    expect(period(original)).toBe('30.03.2031 bis 26.10.2031');
  });
});
