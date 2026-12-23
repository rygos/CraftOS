using System.Data;
using CraftOS.Context;
using CraftOS.Postgres;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

// An authenticated recipient pulls one explicit delivery. There is no background
// account with access to all people, sites or branches.
public sealed class PeriodDeliveries(TimeTrackingDbContext db, ITenantGate gate, IPeriodDeliveryScope access,
    IPeriodRecipients recipients) : IPeriodDeliveries
{
    public Task<PeriodDeliveryPage> Payroll(Guid tenant, Guid company, Guid? after, CancellationToken ct) =>
        Page(tenant, company, PeriodRecipient.Payroll, after, ct);

    public Task<PeriodDeliveryPage> Projects(Guid tenant, Guid company, Guid? after, CancellationToken ct) =>
        WithProjectRetry(PeriodRecipient.Projects, () => Page(tenant, company, PeriodRecipient.Projects, after, ct), ct);

    // Mobile dispatch already holds a project read lock when requesting the personnel
    // lock. With both writers queued the two readers can otherwise wait on one another
    // across connections. Retry only after releasing the entire failed scope, including
    // its authorization, site checks and page cursor. Never retry a generic I/O error.
    private static async Task<T> WithProjectRetry<T>(PeriodRecipient recipient, Func<Task<T>> run, CancellationToken ct)
    {
        try { return await run(); }
        catch (Exception e) when (recipient == PeriodRecipient.Projects &&
            e is PostgresException or DbUpdateException &&
            e.GetBaseException() is PostgresException { SqlState: PostgresErrorCodes.LockNotAvailable })
        {
            ct.ThrowIfCancellationRequested();
            return await run();
        }
    }

    public Task<DeliveredPeriod> ReceivePayroll(Guid tenant, Guid company, Guid id, ReceivePeriod input, CancellationToken ct) =>
        Receive(tenant, company, PeriodRecipient.Payroll, id, input, ct);

    public Task<DeliveredPeriod> ReceiveProjects(Guid tenant, Guid company, Guid id, ReceivePeriod input, CancellationToken ct) =>
        Receive(tenant, company, PeriodRecipient.Projects, id, input, ct);

    internal static bool Allowed(ModuleActor actor, Guid company, PeriodRecipient recipient) =>
        actor.Companies.Any(c => c.Id == company) && recipient switch
        {
            PeriodRecipient.Payroll => actor.Can("payroll.periods.receive"),
            PeriodRecipient.Projects => actor.Can("projects.periods.receive") && actor.Can("projects.time.read") &&
                actor.Can("projects.directory.read") && actor.Can("projects.orders.read") &&
                actor.Can("crm.customers.read") && actor.Can("crm.properties.read"),
            _ => false
        };

    private Task<T> Scope<T>(Guid tenant, Guid company, PeriodRecipient recipient,
        Func<ModuleActor, Guid, IQueryable<PeriodDelivery>, Task<T>> action, CancellationToken ct)
    {
        if (tenant == Guid.Empty || company == Guid.Empty) throw Invalid();
        var operation = recipient == PeriodRecipient.Payroll ? "time_tracking.period_payroll" : "time_tracking.period_projects";
        return db.RunScoped(gate, tenant, operation, actor => Allowed(actor, company, recipient), async actor =>
        {
            // Held through the independent recipient commit. The membership lock
            // also spans the callback, while each database retains its own transaction.
            var staff = $"{tenant:N}/{company:N}";
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.personnel'), hashtext({staff}))", ct);
            await LockStatus(actor.UserId, ct);
            await access.CheckSession(ct);
            var branch = await access.Branch(tenant, company, ct) ?? throw Forbidden();
            if (branch == Guid.Empty) throw Forbidden();
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.company_id', {company.ToString()}, true),
                       set_config('craftos.branch_id', {branch.ToString()}, true)
                """, ct);
            var rows = db.Set<PeriodDelivery>().AsNoTracking().Where(d =>
                d.TenantId == tenant && d.CompanyId == company && d.BranchId == branch && d.Recipient == recipient);
            var result = await action(actor, branch, rows);
            // The final read or saved ACK may have waited on a database lock.
            await access.CheckSession(ct);
            return result;
        }, ct, IsolationLevel.ReadCommitted);
    }

    // Paired with Identity.UserService.Update. No account data is read here.
    // The personnel and membership guards alone do not serialize account suspension.
    private Task LockStatus(Guid id, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.account_status'), hashtext({id.ToString("N")}))", ct);

    private Task<DateTime> Now(CancellationToken ct) =>
        db.Database.SqlQueryRaw<DateTime>("SELECT clock_timestamp() AS \"Value\"").SingleAsync(ct);

    private static string LockKey(PeriodDelivery d) =>
        $"{d.TenantId:N}/{d.CompanyId:N}/{d.PeriodId:N}/{d.Recipient}";

    // Preflight may have checked several sites. Never wait here with an old
    // authorization decision. A contender must begin a fresh request.
    private Task<bool> TryClaimLock(PeriodDelivery d, CancellationToken ct) =>
        db.Database.SqlQuery<bool>($"""
            SELECT pg_try_advisory_xact_lock(hashtext('craftos.period_delivery'), hashtext({LockKey(d)})) AS "Value"
            """).SingleAsync(ct);

    private IQueryable<PeriodAttempt> Attempts(PeriodDelivery d) =>
        db.Set<PeriodAttempt>().AsNoTracking().Where(a => a.TenantId == d.TenantId && a.CompanyId == d.CompanyId &&
            a.PeriodId == d.PeriodId && a.Recipient == d.Recipient).OrderByDescending(a => a.ClaimedAt);

    private Task<PeriodAcknowledgement?> Receipt(PeriodDelivery d, CancellationToken ct) =>
        db.Set<PeriodAcknowledgement>().AsNoTracking().SingleOrDefaultAsync(a => a.TenantId == d.TenantId &&
            a.CompanyId == d.CompanyId && a.PeriodId == d.PeriodId && a.Recipient == d.Recipient, ct);

    private async Task<PeriodProjection> Projection(PeriodDelivery d, CancellationToken ct) =>
        await db.Set<PeriodProjection>().AsNoTracking().SingleOrDefaultAsync(p => p.TenantId == d.TenantId &&
            p.CompanyId == d.CompanyId && p.PeriodId == d.PeriodId && p.Recipient == d.Recipient, ct) ?? throw Conflict();

    private enum Check { List, Reserve, Deliver }

    private async Task<bool> Open(PeriodDelivery d, Check check, CancellationToken ct)
    {
        await LockStatus(d.ApplicantId, ct);
        if (!await access.Matches(d.TenantId, d.CompanyId, d.BranchId, d.EmployeeId, d.ApplicantId,
            d.ApplicantMembershipId, d.Recipient == PeriodRecipient.Projects ? d.PeriodId : null, ct)) return false;
        await db.Database.ExecuteSqlAsync(
            $"SELECT set_config('craftos.period_id', {d.PeriodId.ToString()}, true)", ct);
        if (check == Check.Deliver) return true;
        ReleasedProjects projects;
        try
        {
            var projection = await Projection(d, ct);
            if (d.Recipient == PeriodRecipient.Payroll)
            {
                _ = PeriodProjectionWriter.Payroll(d, projection);
                return true;
            }
            projects = PeriodProjectionWriter.Projects(d, projection);
        }
        catch (ModuleException error) when (error.Failure == Failure.Conflict)
        {
            // An unverified project payload cannot establish site visibility, even
            // when the caller already knows the ID. Do not disclose its existence.
            recipients.ReportInvalidProjection();
            if (check == Check.List || d.Recipient == PeriodRecipient.Projects) return false;
            throw;
        }
        return await recipients.ProjectsVisible(d.TenantId, d.CompanyId, d.BranchId, projects, ct);
    }

    private async Task<PeriodDeliveryPage> Page(Guid tenant, Guid company, PeriodRecipient recipient, Guid? after,
        CancellationToken ct)
    {
        if (after == Guid.Empty) throw Invalid();
        const int size = 20;
        var items = new List<PeriodDeliveryItem>(size);
        (Guid User, Guid Member, Guid Branch)? binding = null;
        Guid? end = null;
        Guid? next = null;
        // A branch can contain many entries hidden by current site or account
        // restrictions. Release locks after every batch, and never send a hidden
        // cursor to the caller. Bound even a busy queue by its initial last ID.
        while (true)
        {
            var done = await Scope(tenant, company, recipient, async (actor, branch, rows) =>
            {
                binding ??= (actor.UserId, actor.MembershipId, branch);
                if (binding != (actor.UserId, actor.MembershipId, branch)) throw Forbidden();
                end ??= await rows.OrderByDescending(r => r.PeriodId).Select(r => (Guid?)r.PeriodId)
                    .FirstOrDefaultAsync(ct);
                if (end is not Guid last) return true;
                var query = after is Guid cursor ? rows.Where(r => r.PeriodId.CompareTo(cursor) > 0) : rows;
                var batch = await query.Where(r => r.PeriodId.CompareTo(last) <= 0)
                    .OrderBy(r => r.PeriodId).Take(size).ToArrayAsync(ct);
                var now = await Now(ct);
                var visible = new Dictionary<Guid, bool>();
                foreach (var d in batch)
                {
                    after = d.PeriodId;
                    visible[d.PeriodId] = await Open(d, Check.List, ct);
                    if (!visible[d.PeriodId]) continue;
                    if (items.Count == size)
                    {
                        next = items[^1].Id;
                        return true;
                    }
                    var ack = await Receipt(d, ct);
                    var expires = ack is null ? await Attempts(d).Select(a => (DateTime?)a.ExpiresAt).FirstOrDefaultAsync(ct) : null;
                    // Opening another ID changes the transaction's read scope. Finish
                    // the current receipt first and expose only a separately visible link.
                    Guid? previous = null;
                    if (d.PreviousId is Guid prior)
                    {
                        if (!visible.TryGetValue(prior, out var allowed))
                        {
                            var earlier = await rows.SingleOrDefaultAsync(p => p.PeriodId == prior, ct);
                            allowed = earlier is not null && await Open(earlier, Check.List, ct);
                        }
                        if (allowed) previous = prior;
                    }
                    items.Add(new(d.PeriodId, d.Month, d.Version, previous, ack?.ReceiptId, ack?.ReceivedAt,
                        expires > now ? expires : null));
                }
                return batch.Length < size || after == last;
            }, ct);
            if (done) return new(items.ToArray(), next);
        }
    }

    private sealed record Claim(Guid Token, Guid User, Guid Membership, Guid Branch, DeliveredPeriod? Prior);

    private Task<Claim> Reserve(Guid tenant, Guid company, PeriodRecipient recipient, Guid id, long version,
        CancellationToken ct) =>
        Scope(tenant, company, recipient, async (actor, branch, rows) =>
        {
            var d = await rows.SingleOrDefaultAsync(r => r.PeriodId == id, ct) ?? throw Missing();
            if (!await Open(d, Check.Reserve, ct)) throw Missing();
            if (d.Version != version) throw Conflict();
            if (!await TryClaimLock(d, ct)) throw Conflict();
            if (await Receipt(d, ct) is { } ack)
                return new Claim(Guid.Empty, actor.UserId, actor.MembershipId, branch,
                    new(id, version, ack.ReceiptId, ack.ReceivedAt));

            var now = await Now(ct);
            if (await Attempts(d).AnyAsync(a => a.ExpiresAt > now, ct)) throw Conflict();
            var token = Guid.NewGuid();
            db.Add(new PeriodAttempt(tenant, company, id, recipient, token, actor.UserId, actor.MembershipId,
                now, now.AddSeconds(30)));
            await db.SaveChangesAsync(ct);
            return new Claim(token, actor.UserId, actor.MembershipId, branch, null);
        }, ct);

    private async Task<DeliveredPeriod> Receive(Guid tenant, Guid company, PeriodRecipient recipient, Guid id,
        ReceivePeriod input, CancellationToken ct)
    {
        if (id == Guid.Empty || input.Version <= 0) throw Invalid();
        var claim = await WithProjectRetry(recipient,
            () => Reserve(tenant, company, recipient, id, input.Version, ct), ct);
        if (claim.Prior is { } previous) return previous;

        // Reserve has committed. If the process disappears now, a new attempt may
        // take over after the lease. Re-authorize both bindings before every handoff.
        return await WithProjectRetry(recipient, () => Scope(tenant, company, recipient, async (actor, branch, rows) =>
        {
            if (claim.User != actor.UserId || claim.Membership != actor.MembershipId || claim.Branch != branch)
                throw Forbidden();
            var d = await rows.SingleOrDefaultAsync(r => r.PeriodId == id, ct) ?? throw Missing();
            if (d.Version != input.Version || !await Open(d, Check.Deliver, ct)) throw Missing();
            var attempt = await Attempts(d).FirstOrDefaultAsync(ct) ?? throw Conflict();
            if (attempt.ClaimId != claim.Token || attempt.ExpiresAt <= await Now(ct)) throw Conflict();

            var projection = await Projection(d, ct);
            var receipt = recipient switch
            {
                PeriodRecipient.Payroll => await recipients.Payroll(tenant, company, branch,
                    PeriodProjectionWriter.Payroll(d, projection), ct),
                PeriodRecipient.Projects => await recipients.Projects(tenant, company, branch,
                    PeriodProjectionWriter.Projects(d, projection), ct),
                _ => throw Forbidden()
            };

            // The receiver committed independently. A lost reply or stale lease
            // leaves the same message available for idempotent re-delivery.
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtext('craftos.period_delivery'), hashtext({LockKey(d)}))", ct);
            var completed = await Now(ct);
            if (receipt.PeriodId != id || receipt.Id == Guid.Empty || receipt.ReceivedAt.Kind != DateTimeKind.Utc ||
                receipt.ReceivedAt > completed || attempt.ExpiresAt <= completed ||
                await Attempts(d).Select(a => a.ClaimId).FirstAsync(ct) != claim.Token) throw Conflict();
            var acknowledgement = new PeriodAcknowledgement(tenant, company, id, recipient, claim.Token,
                receipt.Id, receipt.ReceivedAt, completed);
            db.Add(acknowledgement);
            db.Add(PeriodTransferMetadataModel.Receipt(acknowledgement));
            await db.SaveChangesAsync(ct);
            return new DeliveredPeriod(id, d.Version, receipt.Id, receipt.ReceivedAt);
        }, ct), ct);
    }
}
