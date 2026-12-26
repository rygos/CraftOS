using System.Data;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.Postgres;
using CraftOS.Scheduling.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

internal sealed record LinkState(Guid Generation, string Status, Guid? Lease = null, DateTime? Until = null,
    string? Failure = null, DateTime? CheckedUtc = null, DateOnly? From = null, ExternalBusy[]? Busy = null)
{
    internal bool InUse => Lease.HasValue && Until > DateTime.UtcNow;
}

internal sealed class CalendarStore(SchedulingDbContext db, ITenantGate gate, IDedicatedCalendarSession access)
{
    internal Task<T> Execute<T>(Guid tenant, Guid company, string provider, bool write,
        Func<CalendarSession, Task<T>> action, CancellationToken ct) =>
        db.RunScoped(gate, tenant, write ? "scheduling.calendar.write" : "scheduling.calendar.read",
            a => a.Owner && a.Companies.Any(c => c.Id == company), async actor =>
            {
                var profile = CalendarProfile.Read().SingleOrDefault(p => p.Provider == provider && p.Matches(actor, company))
                    ?? throw Forbidden();
                if (write)
                {
                    var key = tenant.ToString("N");
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.schedule'), hashtext({key}))", ct);
                }
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.company_id', {company.ToString()}, true),
                           set_config('craftos.calendar_connection', {profile.Connection.ToString()}, true)
                    """, ct);
                // Recheck identity after any scheduler-lock wait. A membership lock is not a session lock.
                await access.Check(profile.SyntheticPort.HasValue, ct);
                var session = new CalendarSession(db, profile, actor.MembershipId);
                await session.Load(ct);
                var result = await action(session);
                // A credential can be revoked while the action is reading or before its local commit.
                await access.Check(profile.SyntheticPort.HasValue, ct);
                if (write) await session.Commit(ct);
                return result;
            }, ct, write ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead);
}

internal sealed class CalendarSession(SchedulingDbContext db, CalendarProfile profile, Guid member)
{
    internal CalendarProfile Profile => profile;
    internal LinkState Link { get; set; } = new(Guid.Empty, "disconnected");
    internal Dictionary<Guid, DeliveryStatus> Deliveries { get; } = [];
    private readonly Dictionary<Guid, DeliveryStatus> original = [];
    private LinkState? saved;
    private byte[]? vault;
    private bool replaced;
    private sealed record Stored(string Binding, string Destination, string Provider, byte[]? Vault, string Document);

    internal async Task Load(CancellationToken ct)
    {
        var row = await db.Database.SqlQuery<Stored>($"""
            SELECT binding AS "Binding", destination AS "Destination", provider AS "Provider", vault AS "Vault", state::text AS "Document"
            FROM scheduling.calendar_link WHERE tenant_id={profile.Tenant}
                AND company_id={profile.Company} AND connection_id={profile.Connection}
            """).SingleOrDefaultAsync(ct);
        if (row is null) return;
        if (row.Provider != profile.Provider || row.Binding != profile.Binding || row.Destination != profile.Destination)
            throw Forbidden();
        Link = saved = JsonSerializer.Deserialize<LinkState>(row.Document)!;
        vault = row.Vault;
        var rows = await db.Database.SqlQuery<string>($"""
            SELECT delivery::text AS "Value" FROM scheduling.calendar_outbox WHERE tenant_id={profile.Tenant}
                AND company_id={profile.Company} AND connection_id={profile.Connection}
            """).ToListAsync(ct);
        foreach (var json in rows)
        {
            var entry = JsonSerializer.Deserialize<DeliveryStatus>(json)!;
            Deliveries.Add(entry.Ticket, entry);
            original.Add(entry.Ticket, entry);
        }
    }

    internal CalendarSecrets Open() => CalendarSecrets.Open(profile, member, Link.Generation, vault);

    internal void Protect(CalendarSecrets? value)
    {
        vault = value?.Seal(profile, member, Link.Generation);
        replaced = true;
    }

    internal void RequireActive()
    {
        if (Link.Status != "connected") throw Forbidden();
        if (Link.InUse) throw Conflict();
    }

    internal DeliveryStatus Find(Guid id) => Deliveries.TryGetValue(id, out var item) ? item : throw Missing();

    internal CalendarConnection View()
    {
        if (Link.Status != "connected")
            return new(profile.Provider, Link.Status == "working" && !Link.InUse ? "reconnect" : Link.Status,
                null, null, [], []);
        var deliveries = Deliveries.Values.OrderBy(r => r.StartUtc).ToArray();
        // Lease expiry permits recovery. It cannot certify the window left by an interrupted worker.
        if (Link.Lease.HasValue)
            return new(profile.Provider, Link.InUse ? "working" : "unavailable", null, null, [], deliveries);
        var now = DateTime.UtcNow;
        var fresh = Link.Failure is null && Link.CheckedUtc <= now && Link.CheckedUtc > now.AddMinutes(-15);
        return new(profile.Provider, Link.Failure ?? "connected", Link.CheckedUtc,
            fresh ? Link.From : null, fresh ? Link.Busy ?? [] : [], deliveries);
    }

    internal async Task<CalendarTransfer> Release(Guid id, long revision, CancellationToken ct)
    {
        // Read the latest version before filtering it. A later private revision invalidates the old release.
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('craftos.operation','scheduling.read',true)", ct);
        var row = await db.Set<Appointment>().AsNoTracking()
            .Where(a => a.TenantId == profile.Tenant && a.CompanyId == profile.Company && a.Id == id)
            .OrderByDescending(a => a.Revision).FirstOrDefaultAsync(ct);
        var allocated = await db.Set<Allocation>().AsNoTracking().AnyAsync(a => a.TenantId == profile.Tenant &&
            a.CompanyId == profile.Company && a.AppointmentId == id, ct);
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('craftos.operation','scheduling.calendar.write',true)", ct);
        if (allocated || row is null || row.PrivateMemberId is not null || row.EmployeeId is not null || row.Count != 1 ||
            row.Cancelled || row.Revision != revision) throw Conflict();
        var plan = JsonSerializer.Deserialize<AppointmentPlan>(row.Content)!;
        if (plan.Private || plan.EmployeeId is not null || plan.Channel is not null || plan.Status != "confirmed")
            throw Conflict();
        var slot = new CalendarSlot(id, revision, plan.Day, plan.At!, plan.Zone!, plan.Minutes);
        var target = profile.Target;
        var release = new CalendarRelease(target, ConnectionAccess.Authorized, true, slot);
        if (CalendarSync.Prepare(target, slot, release, target, out var transfer) is not null ||
            row.StartUtc != transfer.StartUtc || row.EndUtc != transfer.EndUtc) throw Conflict();
        return transfer;
    }

    internal async Task Commit(CancellationToken ct)
    {
        if (Link != saved || replaced)
        {
            var state = JsonSerializer.Serialize(Link);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO scheduling.calendar_link
                    (tenant_id,company_id,connection_id,membership_id,actor_id,provider,destination,binding,vault,state)
                VALUES ({profile.Tenant},{profile.Company},{profile.Connection},{member},{profile.Owner},
                    {profile.Provider},{profile.Destination},{profile.Binding},{vault}::bytea,{state}::jsonb)
                ON CONFLICT (tenant_id,company_id,connection_id)
                    DO UPDATE SET vault=EXCLUDED.vault,state=EXCLUDED.state
                """, ct);
        }
        foreach (var item in Deliveries.Values.Where(item => original.GetValueOrDefault(item.Ticket) != item))
        {
            var json = JsonSerializer.Serialize(item);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO scheduling.calendar_outbox
                    (tenant_id,company_id,connection_id,membership_id,actor_id,ticket,appointment_id,revision,delivery)
                VALUES ({profile.Tenant},{profile.Company},{profile.Connection},{member},{profile.Owner},
                    {item.Ticket},{item.Appointment},{item.Revision},{json}::jsonb)
                ON CONFLICT (tenant_id,company_id,connection_id,ticket) DO UPDATE SET delivery=EXCLUDED.delivery
                """, ct);
        }
    }
}
