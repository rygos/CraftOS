import type { BookingSession } from './BookedDispatch';
import type { Session } from './SignInPanel';
import type { Access, Account, Tenant } from './workspace';

type Request = (path: string, method: string, body: object | undefined,
  cancellation: AbortSignal, bearer: string) => Promise<Response>;
export type BoardSession = NonNullable<ReturnType<BoardSessions['capture']>>;

const scopeId = (id: string) => typeof id === 'string' && id !== '00000000-0000-0000-0000-000000000000' &&
  /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/.test(id);

// Owned by TenantPage. One navigation generation, even when reopening the same tenant.
export class BoardSessions {
  private generation = 0;
  private controller?: AbortController;
  // One in-memory scope match only. Never keep a session, request or booking here.
  private unresolvedScope?: { actorId: string; tenantId: string; companyId: string };

  // Capture before the host requests identity or a tenant. A late response cannot
  // reconcile the notice of a subsequent navigation, even with the same bearer.
  observation(access: { readonly current: string }) {
    const generation = this.generation, bearer = access.current;
    const current = () => !!bearer && generation === this.generation && access.current === bearer;
    return {
      current,
      observeActor: (actorId: string, profileId?: string) => {
        if (current() && scopeId(actorId) && actorId === profileId && this.unresolvedScope?.actorId !== actorId)
          this.unresolvedScope = undefined;
      },
      observeTenant: (tenantId: string, actorId?: string) => {
        if (!current()) return false;
        this.invalidate(); // capture any unsettled write before comparing the confirmed selection
        const scope = this.unresolvedScope;
        if (scope && scope.actorId === actorId && scopeId(tenantId) && scope.tenantId !== tenantId)
          this.unresolvedScope = undefined;
        return true;
      }
    };
  }

  logout() {
    this.invalidate();
    this.unresolvedScope = undefined;
  }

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

    let displayedCompany: string | undefined;
    const remember = (companyId: string) => {
      // The child reports only a submitted, unsettled attempt. Include the synchronous
      // abort during invalidate() and expiry, but never accept a detached generation.
      if (this.controller === controller && displayedCompany === companyId) this.unresolvedScope = { actorId, tenantId, companyId };
    };
    const displayCompany = (companyId: string) => {
      if (!companyId || !current()) return false;
      // Called only for a successfully displayed board, not a pending company request.
      displayedCompany = companyId;
      const scope = this.unresolvedScope;
      if (scope && (scope.actorId !== actorId || scope.tenantId !== tenantId || scope.companyId !== companyId))
        this.unresolvedScope = undefined;
      return this.unresolvedScope !== undefined;
    };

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
      signal: controller.signal, deadline, current, remember, displayCompany, bind };
  }
}
