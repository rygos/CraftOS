import { describe, expect, it } from 'vitest';
import { accountMembershipState, type MembershipTarget } from './AccountPreparation';

describe('explicit selected tenant membership presentation', () => {
  const tenant: MembershipTarget = {
    id: 'tenant', name: 'Werkstatt', revision: 3, canManage: true, members: ['owner', 'existing']
  };
  const user = { id: 'new', handle: 'montage', enabled: true };
  it('offers active account only in the explicitly manageable current tenant with a mutation callback', () => {
    expect(accountMembershipState(tenant, user, true)).toBe('offer');
    expect(accountMembershipState(undefined, user, true)).toBe('unavailable');
    expect(accountMembershipState({ ...tenant, canManage: false }, user, true)).toBe('unavailable');
    expect(accountMembershipState(tenant, user, false)).toBe('unavailable');
    expect(accountMembershipState(tenant, { ...user, enabled: false }, true)).toBe('unavailable');
  });
  it('displays membership by immutable ID, not matching handle/name or account status', () => {
    expect(accountMembershipState(tenant, { ...user, id: 'existing', enabled: false }, true)).toBe('member');
    expect(accountMembershipState(tenant, { ...user, id: 'owner' }, true)).toBe('member');
    expect(accountMembershipState({ ...tenant, id: 'other', members: ['owner'] }, { ...user, id: 'existing' }, true)).toBe('offer');
  });
});
