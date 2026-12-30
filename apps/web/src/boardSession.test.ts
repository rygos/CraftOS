import { afterEach, expect, test, vi } from 'vitest';
import { BoardSessions } from './boardSession';
import type { Access, Tenant } from './workspace';

const epoch = Date.parse('2031-01-01T10:00:00Z');
const at = (seconds: number) => new Date(epoch + seconds * 1000).toISOString();
const session = { access: 'synthetic', sessionId: 'one', expiresAt: at(60), absoluteEnd: at(50) };
const tenant = { id: 'north', canManage: false } as Tenant;
const account = { userId: 'a', tenantIds: ['north'] };
const board = new BoardSessions();
const rights = { board: true } as Access;
const disconnect = vi.fn();
const request = vi.fn(async () => Response.json({ ok: true }));
function open() {
  vi.useFakeTimers().setSystemTime(epoch);
  return board.capture(session, tenant, account, 'a', rights, request, disconnect)!;
}
afterEach(() => { board.invalidate(); vi.useRealTimers(); vi.clearAllMocks(); });

test('no bearer alone, owner, unknown profile, other tenant or malformed deadline', () => {
  open();
  for (const auth of [undefined, { ...session, sessionId: '' }, { ...session, absoluteEnd: '' },
    { ...session, expiresAt: at(0) }]) {
    expect(board.capture(auth, tenant, account, 'a', rights, request, disconnect)).toBeUndefined();
  }
  for (const scope of [{ ...tenant, canManage: true }, { ...tenant, id: 'south' }]) {
    expect(board.capture(session, scope, account, 'a', rights, request, disconnect)).toBeUndefined();
  }
  expect(board.capture(session, tenant, account, 'b', rights, request, disconnect)).toBeUndefined();
  expect(request).not.toHaveBeenCalled();
});

test('the earlier of booking end and either personal deadline fences requests and JSON completion', async () => {
  const view = open();
  const exit = new AbortController();
  const live = view.bind('work', at(80), exit.signal);
  expect(live.expiresAt).toBe(epoch + 50000);
  const short = view.bind('work', at(10), exit.signal);
  vi.setSystemTime(at(10));
  await expect(short.api('/example')).rejects.toMatchObject({ name: 'AbortError' });
  expect(request).not.toHaveBeenCalled();
  const json = vi.fn(async () => { vi.setSystemTime(at(50)); return {}; });
  request.mockResolvedValueOnce({ json } as unknown as Response);
  await expect(live.api('/example')).rejects.toMatchObject({ name: 'AbortError' });
  expect(json).toHaveBeenCalledOnce();
  expect(request).toHaveBeenCalledWith('/tenants/north/example', 'GET', undefined,
    expect.any(AbortSignal), session.access);
  expect(disconnect).not.toHaveBeenCalled();
});

test('shorter access expiry, cancellation and invalid booking end deny an otherwise current view', async () => {
  open();
  const view = board.capture({ ...session, expiresAt: at(5) }, tenant, account, 'a', rights, request, disconnect)!;
  const exit = new AbortController();
  const personal = view.bind('work', at(10), exit.signal);
  expect(personal.expiresAt).toBe(epoch + 5000);
  await expect(view.bind('work', '', exit.signal).api('/example')).rejects.toMatchObject({ name: 'AbortError' });
  await expect(personal.api('/example', 'GET', undefined, AbortSignal.abort()))
    .rejects.toMatchObject({ name: 'AbortError' });
  vi.setSystemTime(at(5));
  await expect(personal.api('/example')).rejects.toMatchObject({ name: 'AbortError' });
  expect(request).not.toHaveBeenCalled();
});

test('leaving the booking before the response prevents even parsing a late body', async () => {
  const exit = new AbortController();
  const live = open().bind('work', at(20), exit.signal);
  const json = vi.fn();
  request.mockResolvedValueOnce({ json } as unknown as Response);
  const pending = live.api('/example');
  exit.abort();
  await expect(pending).rejects.toMatchObject({ name: 'AbortError' });
  expect(json).not.toHaveBeenCalled();
  expect(live.signal.aborted).toBe(true);
});

test('late 401 cannot end a different generation even for the same tenant and user', async () => {
  const old = open().bind('work', at(20), new AbortController().signal);
  request.mockRejectedValueOnce(401);
  const pending = old.api('/example');
  const next = board.capture({ ...session, access: 'renewed' }, tenant, account, 'a', rights, request, disconnect)!
    .bind('work', at(20), new AbortController().signal);
  expect(next.generation).not.toBe(old.generation);
  expect(old.signal.aborted).toBe(true);
  await expect(pending).rejects.toMatchObject({ name: 'AbortError' });
  expect(disconnect).not.toHaveBeenCalled();
  request.mockRejectedValueOnce(401);
  await expect(next.api('/example')).rejects.toBe(401);
  expect(disconnect).toHaveBeenCalledOnce();
});

const firstActor = '00000000-0000-4000-8000-000000000001';
const otherActor = '00000000-0000-4000-8000-000000000002';
const firstTenant = '00000000-0000-4000-8000-000000000003';
const otherTenant = '00000000-0000-4000-8000-000000000004';

function pendingBoard() {
  vi.useFakeTimers().setSystemTime(epoch);
  const host = new BoardSessions();
  const access = { current: session.access };
  const show = () => host.capture(session, { ...tenant, id: firstTenant },
    { userId: firstActor, tenantIds: [firstTenant] }, firstActor, rights, request, disconnect)!;
  const view = show();
  expect(view.displayCompany('work')).toBe(false);
  view.signal.addEventListener('abort', () => view.remember('work'));
  return { host, access, show };
}

test('a verified different actor erases the notice even without an intervening board', () => {
  const { host, access, show } = pendingBoard();
  host.invalidate();
  host.observation(access).observeActor(otherActor, otherActor);
  host.invalidate();
  host.observation(access).observeActor(firstActor, firstActor);
  expect(show().displayCompany('work')).toBe(false);
});

test('confirmed tenant change reconciles after the synchronous abort and cannot resurrect on return', () => {
  const { host, access, show } = pendingBoard();
  expect(host.observation(access).observeTenant(otherTenant, firstActor)).toBe(true);
  expect(host.observation(access).observeTenant(firstTenant, firstActor)).toBe(true);
  expect(show().displayCompany('work')).toBe(false);
});

test('stale generation, changed bearer and unverified identity cannot erase an unsettled write', () => {
  const { host, access, show } = pendingBoard();
  const oldPage = host.observation(access);
  host.invalidate();
  oldPage.observeActor(otherActor, otherActor);
  expect(oldPage.observeTenant(otherTenant, firstActor)).toBe(false);
  const oldBearer = host.observation(access);
  access.current = 'renewed';
  oldBearer.observeActor(otherActor, otherActor);
  expect(oldBearer.observeTenant(otherTenant, firstActor)).toBe(false);
  const identity = host.observation(access);
  identity.observeActor(otherActor);
  identity.observeActor(otherActor, firstActor);
  identity.observeActor('unknown', 'unknown');
  identity.observeActor(firstActor, firstActor);
  host.observation(access).observeTenant(otherTenant, undefined);
  host.observation(access).observeTenant('', firstActor);
  host.observation(access).observeTenant(firstTenant, firstActor);
  expect(show().displayCompany('work')).toBe(true);
});
