import type { BookingSession } from './BookedDispatch';
import type { Session } from './SignInPanel';
import type { Access, Account, Tenant } from './workspace';

type Request = (path: string, method: string, body: object | undefined,
  cancellation: AbortSignal, bearer: string) => Promise<Response>;
export type BoardSession = NonNullable<ReturnType<BoardSessions['capture']>>;

// Owned by TenantPage. One navigation generation, even when reopening the same tenant.
export class BoardSessions {
  private generation = 0;
  private controller?: AbortController;

  invalidate() {
    this.generation++;
    this.controller?.abort();
    this.controller = undefined;
  }

  capture(session: Session | undefined, tenant: Tenant, account: Account | undefined,
    profileId: string | undefined, rights: Access | undefined, request: Request, unauthorized: () => void) {
    this.invalidate();
    if (!session?.access || !session.sessionId || !account?.userId || profileId !== account.userId ||
        !account.tenantIds.includes(tenant.id) || tenant.canManage !== false || !rights) return;
    const { access, sessionId, expiresAt, absoluteEnd } = session;
    const deadline = Math.min(Date.parse(expiresAt), Date.parse(absoluteEnd));
    if (!Number.isFinite(deadline) || Date.now() >= deadline) return;
    const tenantId = tenant.id, actorId = account.userId, generation = this.generation;
    const controller = this.controller = new AbortController();
    const current = () => generation === this.generation && !controller.signal.aborted && Date.now() < deadline;

    function bind(companyId: string, endUtc: string, exit: AbortSignal): BookingSession {
      const signal = AbortSignal.any([controller.signal, exit]);
      const until = Math.min(deadline, Date.parse(endUtc));
      const live = () => current() && !signal.aborted && Date.now() < until;
      return { tenantId, actorId, companyId, generation, expiresAt: until, signal, current: live,
        async api<T>(path: string, method = 'GET', body?: object, cancel?: AbortSignal, sent?: () => void) {
          const combined = cancel ? AbortSignal.any([signal, cancel]) : signal;
          function check() {
            if (!live() || combined.aborted) throw new DOMException('Ansicht geschlossen', 'AbortError');
          }
          check();
          try {
            const responsePending = request('/tenants/' + tenantId + path, method, body, combined, access);
            if (method === 'POST') sent?.();
            const response = await responsePending;
            check();
            const result: T = await response.json();
            check();
            return result;
          } catch (error) {
            check();
            if (error === 401) unauthorized();
            throw error;
          }
        } };
    }
    return { tenantId, actorId, sessionId, generation, rights, owner: tenant.canManage,
      signal: controller.signal, deadline, current, bind };
  }
}
