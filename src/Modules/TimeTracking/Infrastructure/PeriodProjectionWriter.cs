using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

internal static class PeriodProjectionWriter
{
    internal sealed record Bounds(Guid Id, Guid Sheet, long Start, long End, Guid ProjectId, long ProjectRevision,
        Guid OrderId, Guid TaskId, bool Billable);

    // Exclusively under the same person lock as submission. Use the already verified
    // in-memory source. No read of period_source is needed by the runtime, ever.
    internal static async Task Stage(TimeTrackingDbContext db, PeriodSubmission p, PeriodSource source, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync(
            "SELECT set_config('craftos.operation', 'time_tracking.period_self', true)", ct);
        var root = p.PreviousId is null ? p.Id :
            await db.Periods(p.TenantId, p.CompanyId).Where(x => x.EmployeeId == p.EmployeeId &&
                x.Month == p.Month && x.PreviousId == null && db.Set<PeriodDecision>().Any(d =>
                    d.TenantId == p.TenantId && d.CompanyId == p.CompanyId && d.PeriodId == x.Id && d.Approved))
                .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct) ?? throw Conflict();
        var projections = await Freeze(db, p, source, root, ct);
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.period_id', {p.Id.ToString()}, true),
                   set_config('craftos.operation', 'time_tracking.period_submit', true)
            """, ct);
        db.AddRange(projections);
        db.AddRange(projections.Select(PeriodTransferMetadataModel.Seal));
    }

    internal static async Task<PeriodProjection[]> Freeze(TimeTrackingDbContext db, PeriodSubmission p,
        PeriodSource source, Guid root, CancellationToken ct)
    {
        var (report, shifts) = PeriodHandoff.VerifySource(p, source);
        if (root == Guid.Empty || (root == p.Id) != (p.PreviousId is null)) throw Conflict();
        var lines = new List<ReleasedAllocation>();
        foreach (var shift in shifts)
        {
            if (shift.Allocations.Length == 0) continue;
            // Keep the existing one-sheet read scope. Never load the actor, note,
            // customer, site or any mutable project record to construct the message.
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.timesheet_id', {shift.Sheet.ToString()}, true),
                       set_config('craftos.operation', 'time_tracking.allocations', true)
                """, ct);
            var ids = shift.Allocations.Select(a => a.Id).ToArray();
            var frozen = await db.Set<Allocation>().AsNoTracking().Where(a => a.TenantId == p.TenantId &&
                a.CompanyId == p.CompanyId && a.EmployeeId == p.EmployeeId && a.TimesheetId == shift.Sheet &&
                ids.Contains(a.Id)).Select(a => new Bounds(a.Id, a.TimesheetId, a.StartUtcTicks, a.EndUtcTicks,
                    a.ProjectId, a.ProjectRevision, a.OrderId, a.TaskId, a.Billable)).ToDictionaryAsync(a => a.Id, ct);
            foreach (var span in shift.Allocations)
            {
                if (!frozen.TryGetValue(span.Id, out var item)) throw Conflict();
                lines.Add(ProjectLine(p, shift.Sheet, span, item));
            }
        }

        return [Seal(p, root, PeriodRecipient.Payroll, report.TotalsTicks),
                Seal(p, root, PeriodRecipient.Projects, lines.ToArray())];
    }

    private static PeriodDelivery Address(PeriodSubmission p, PeriodRecipient recipient) =>
        new(p.TenantId, p.CompanyId, p.Id, recipient, p.BranchId, p.EmployeeId, p.ActorId,
            p.MembershipId, p.Month, p.Version, p.PreviousId, p.SourceKey);

    // Check both the canonical v1 body and its exact approval route inside TimeTracking.
    // No routing identifiers or hashes are added to either recipient's business payload.
    private static string Digest<T>(PeriodProjection p, PeriodDelivery d, T body) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            p.ContractVersion, p.SeriesId, d.TenantId, d.CompanyId, d.PeriodId, d.Recipient, d.SourceKey,
            d.BranchId, d.EmployeeId, d.ApplicantId, d.ApplicantMembershipId, d.Month, d.Version, d.PreviousId,
            Body = body
        })));

    internal static PeriodProjection Seal<T>(PeriodSubmission p, Guid root, PeriodRecipient recipient, T body)
    {
        var row = new PeriodProjection(p.TenantId, p.CompanyId, p.Id, recipient, root, p.SourceKey,
            1, string.Empty, JsonSerializer.Serialize(body));
        return row with { PayloadKey = Digest(row, Address(p, recipient), body) };
    }

    internal static ReleasedAllocation ProjectLine(PeriodSubmission p, Guid sheet, PeriodAllocation span, Bounds row)
    {
        if (row.Id != span.Id || row.Sheet != sheet || row.ProjectId == Guid.Empty || row.ProjectRevision <= 0 ||
            row.OrderId == Guid.Empty || row.TaskId == Guid.Empty || span.Start >= span.End ||
            Math.Max(row.Start, p.StartUtcTicks) != span.Start || Math.Min(row.End, p.EndUtcTicks) != span.End)
            throw Conflict();
        return new(row.Id, row.ProjectId, row.ProjectRevision, row.OrderId, row.TaskId, row.Billable, span.End - span.Start);
    }

    // Only the approval transaction can create these rows. The FK requires both the
    // correct staged projection and the decision. RLS also checks the actual approval.
    internal static void Enqueue(TimeTrackingDbContext db, PeriodSubmission p, PeriodDecision decision)
    {
        PeriodHandoff.CheckApproval(p, decision);
        foreach (var recipient in new[] { PeriodRecipient.Payroll, PeriodRecipient.Projects })
        {
            var delivery = Address(p, recipient);
            db.Add(delivery);
            db.Add(PeriodTransferMetadataModel.Approval(delivery, decision));
        }
    }

    private static ReleasedMonth Reference(PeriodDelivery d, PeriodProjection p, PeriodRecipient recipient)
    {
        if (d.TenantId != p.TenantId || d.CompanyId != p.CompanyId || d.PeriodId != p.PeriodId ||
            d.Recipient != recipient || p.Recipient != recipient || d.SourceKey != p.SourceKey || p.ContractVersion != 1 ||
            p.SeriesId == Guid.Empty || (p.SeriesId == d.PeriodId) != (d.PreviousId is null)) throw Conflict();
        return new(d.PeriodId, p.SeriesId, d.Month, d.Version, d.PreviousId);
    }

    private static T Read<T>(PeriodProjection projection, PeriodDelivery delivery) where T : class
    {
        try
        {
            var payload = projection.Payload;
            var value = JsonSerializer.Deserialize<T>(payload) ?? throw Conflict();
            if (Digest(projection, delivery, value) != projection.PayloadKey ||
                !JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(payload),
                JsonSerializer.SerializeToElement(value))) throw Conflict();
            return value;
        }
        catch (JsonException) { throw Conflict(); }
    }

    internal static ReleasedPayroll Payroll(PeriodDelivery d, PeriodProjection p)
    {
        var reference = Reference(d, p, PeriodRecipient.Payroll);
        var totals = Read<PeriodDurations>(p, d);
        static long Ticks(string s) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value : throw Conflict();
        return new(reference, d.EmployeeId, Ticks(totals.Work), Ticks(totals.Travel), Ticks(totals.Break), Ticks(totals.Gaps));
    }

    internal static ReleasedProjects Projects(PeriodDelivery d, PeriodProjection p)
    {
        var reference = Reference(d, p, PeriodRecipient.Projects);
        var lines = Read<ReleasedAllocation[]>(p, d);
        if (lines.Any(l => l is null)) throw Conflict();
        return new(reference, Array.AsReadOnly(lines));
    }
}
