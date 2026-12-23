using System.Text.Json;
using CraftOS.TimeTracking.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

// Inputs from one trusted history. Runtime projections are written before the source becomes insert-only.
internal sealed record PeriodRelease(PeriodSubmission Submission, PeriodSource Source, PeriodDecision? Decision,
    PeriodWithdrawal? Withdrawal = null, PeriodConflict? Conflict = null);

internal enum PeriodRecipient { None, Payroll, Projects }
internal sealed record PeriodScope(PeriodRecipient Recipient, Guid Tenant, Guid Company, Guid Employee,
    PeriodReference Reference, string SourceKey);

// Only these projections reach the respective test receivers. The routing scope stays local.
internal sealed record PeriodReference(Guid Id, string Month, long Version, Guid? PreviousId);
internal sealed record PayrollBasis(PeriodReference Reference, PeriodDurations TotalsTicks);
internal sealed record ProjectTime(Guid AllocationId, Guid ProjectId, long ProjectRevision, Guid TaskId,
    bool Billable, long Ticks);
internal sealed record ProjectBasis(PeriodReference Reference, IReadOnlyList<ProjectTime> Entries);

internal static class PeriodHandoff
{
    internal static PayrollBasis Payroll(PeriodRelease release, PeriodScope scope)
    {
        var (reference, report, _) = Verify(release, scope, PeriodRecipient.Payroll);
        return new(reference, report.TotalsTicks);
    }

    // Resolve only the immutable allocation IDs frozen into this version, never today's project plan.
    internal static ProjectBasis Projects(PeriodRelease release, PeriodScope scope,
        IReadOnlyDictionary<Guid, Allocation> allocations, IReadOnlySet<Guid> permittedProjects)
    {
        var (reference, _, shifts) = Verify(release, scope, PeriodRecipient.Projects);
        var rows = new List<ProjectTime>();
        foreach (var shift in shifts)
        {
            foreach (var span in shift.Allocations)
            {
                if (!allocations.TryGetValue(span.Id, out var row) || row.Id != span.Id ||
                    row.TenantId != scope.Tenant || row.CompanyId != scope.Company || row.EmployeeId != scope.Employee ||
                    row.TimesheetId != shift.Sheet || row.ProjectId == Guid.Empty || row.ProjectRevision <= 0 ||
                    row.TaskId == Guid.Empty || !permittedProjects.Contains(row.ProjectId) ||
                    Math.Max(row.StartUtcTicks, release.Submission.StartUtcTicks) != span.Start ||
                    Math.Min(row.EndUtcTicks, release.Submission.EndUtcTicks) != span.End) throw Conflict();

                rows.Add(new(row.Id, row.ProjectId, row.ProjectRevision, row.TaskId, row.Billable, span.End - span.Start));
            }
        }
        return new(reference, rows.AsReadOnly());
    }

    private static (PeriodReference Reference, PeriodReport Report, PeriodShift[] Shifts) Verify(
        PeriodRelease release, PeriodScope scope, PeriodRecipient recipient)
    {
        var (p, source, decision, withdrawal, conflict) = release;
        var reference = new PeriodReference(p.Id, p.Month, p.Version, p.PreviousId);
        if (scope.Recipient != recipient || p.TenantId != scope.Tenant || p.CompanyId != scope.Company ||
            p.EmployeeId != scope.Employee || reference != scope.Reference || p.SourceKey != scope.SourceKey)
            throw Forbidden();
        if (withdrawal is not null || conflict is not null) throw Conflict();
        CheckApproval(p, decision);
        var (report, shifts) = VerifySource(p, source);
        return (reference, report, shifts);
    }

    internal static void CheckApproval(PeriodSubmission p, PeriodDecision? decision)
    {
        if (decision is not { Approved: true } || decision.TenantId != p.TenantId ||
            decision.CompanyId != p.CompanyId || decision.PeriodId != p.Id || decision.ReviewerId == Guid.Empty ||
            decision.ActorId == Guid.Empty || decision.MembershipId == Guid.Empty || decision.DecidedAt.Kind != DateTimeKind.Utc ||
            decision.ReviewerId == p.EmployeeId || decision.ActorId == p.ActorId ||
            decision.MembershipId == p.MembershipId || decision.DecidedAt < p.SubmittedAt) throw Conflict();
    }

    internal static (PeriodReport Report, PeriodShift[] Shifts) VerifySource(PeriodSubmission p, PeriodSource source)
    {
        if (p.TenantId == Guid.Empty || p.CompanyId == Guid.Empty || p.EmployeeId == Guid.Empty ||
            p.Id == Guid.Empty || p.BranchId == Guid.Empty || p.ActorId == Guid.Empty || p.MembershipId == Guid.Empty ||
            p.SubmittedAt.Kind != DateTimeKind.Utc || string.IsNullOrEmpty(p.Month) || string.IsNullOrEmpty(p.Report) ||
            string.IsNullOrEmpty(source.Sources) || p.Version <= 0 || p.PreviousId == p.Id || p.PreviousId == Guid.Empty ||
            (p.Version == 1 && p.PreviousId is not null) ||
            source.TenantId != p.TenantId || source.CompanyId != p.CompanyId || source.PeriodId != p.Id)
            throw Conflict();

        var range = PeriodRange.Closed(p.Month, new DateTimeOffset(p.SubmittedAt, TimeSpan.Zero));
        if (p.StartUtcTicks != range.Start || p.EndUtcTicks != range.End) throw Conflict();
        try
        {
            var shifts = JsonSerializer.Deserialize<PeriodShift[]>(source.Sources) ?? throw Conflict();
            if (shifts.Length == 0 && p.PreviousId is null) throw Conflict();
            ValidateSpans(range, p, shifts);
            var snapshot = PeriodRules.Snapshot(shifts);
            if (snapshot.SourceKey != p.SourceKey ||
                !JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(source.Sources),
                    JsonSerializer.SerializeToElement(shifts)) ||
                !JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(p.Report),
                    JsonSerializer.SerializeToElement(snapshot.Report))) throw Conflict();
            return (snapshot.Report, shifts);
        }
        catch (JsonException)
        {
            throw Conflict();
        }
    }

    private static void ValidateSpans(PeriodRange range, PeriodSubmission period, PeriodShift[] shifts)
    {
        var sheets = new HashSet<Guid>();
        var allocations = new HashSet<Guid>();
        var end = range.Start;
        foreach (var shift in shifts)
        {
            if (shift is null || shift.Sheet == Guid.Empty || !sheets.Add(shift.Sheet) ||
                shift.Start < end || shift.Start >= shift.End || shift.End > range.End ||
                shift.Version < 0 || (shift.Version == 0) != (shift.CorrectionId is null) || shift.CorrectionId == Guid.Empty ||
                shift.Activities is null || shift.Allocations is null) throw Conflict();
            end = shift.End;
            var cursor = shift.Start;
            var positions = new HashSet<int>();
            foreach (var activity in shift.Activities)
            {
                if (activity is null || activity.Position < 0 || !positions.Add(activity.Position) ||
                    activity.Start < cursor || activity.Start >= activity.End ||
                    activity.End > end || activity.Kind is not (TimeKind.Work or TimeKind.Travel or TimeKind.Break))
                    throw Conflict();
                cursor = activity.End;
            }

            if (shift.Allocations.Length == 0) continue;
            if (shift.Activities.Length == 0) throw Conflict();
            static DateTimeOffset Instant(long ticks) => new(ticks, TimeSpan.Zero);
            var recorded = new RecordedShift(new(period.TenantId, period.CompanyId, period.EmployeeId, shift.Sheet),
                Instant(shift.Start), Instant(end), shift.Activities.Select(a =>
                    new TimeInterval(a.Kind, Instant(a.Start), Instant(a.End))));
            cursor = shift.Start;
            foreach (var span in shift.Allocations)
            {
                if (span is null || span.Id == Guid.Empty || !allocations.Add(span.Id) || span.Start < cursor ||
                    !AllocationRules.Covered(recorded, span.Start, span.End)) throw Conflict();
                cursor = span.End;
            }
        }
    }
}
