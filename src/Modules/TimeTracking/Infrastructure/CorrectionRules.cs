using CraftOS.Context;
using CraftOS.TimeTracking.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

internal static class CorrectionRules
{
    internal static bool Own(ModuleActor actor, bool write) =>
        actor.Can("timetracking.self.read") && actor.Can("timetracking.self.correct") &&
        (!write || OwnTimeRules.CanRecord(actor));

    internal static bool Review(ModuleActor actor, bool decide) =>
        actor.Can("timetracking.self.read") && actor.Can("timetracking.corrections.read") &&
        (!decide || actor.Can("timetracking.corrections.decide"));

    internal static bool Other(ModuleActor actor, Guid reviewer, Correction request) =>
        actor.UserId != request.ActorId && actor.MembershipId != request.MembershipId &&
        reviewer != request.EmployeeId;

    internal static (long End, string Reason) Validate(RequestCorrection input)
    {
        var reason = input.Reason?.Trim();
        if (input.RequestId == Guid.Empty || input.BaseVersion < 0 || string.IsNullOrEmpty(reason) ||
            reason.Length > 240 || input.Reason!.Any(char.IsControl)) throw Invalid();
        return (OwnTimeRules.Instant(input.End).UtcTicks, reason);
    }

    internal static TimeInterval? LastWork(RecordedShift shift) =>
        shift.Intervals.Where(i => i.Kind == TimeKind.Work).OrderByDescending(i => i.Start)
            .Select(i => (TimeInterval?)i).FirstOrDefault();

    // Always reconstruct from the original. Even after multiple corrections a trailing
    // break, journey or gap must retain the original shift boundary and input order.
    internal static RecordedShift Apply(RecordedShift original, long end)
    {
        var work = LastWork(original) ?? throw Invalid();
        var finish = new DateTimeOffset(end, TimeSpan.Zero);
        var intervals = original.Intervals.Select(i => i == work ? i with { End = finish } : i);
        try
        {
            return new(original.Key, original.Start, work.End == original.End ? finish : original.End, intervals);
        }
        catch (ArgumentException)
        {
            throw Invalid();
        }
    }

    internal static ProposedCorrection View(Correction row) =>
        new(row.Id, row.BaseVersion, new(row.WorkStartUtcTicks, DateTimeKind.Utc),
            new(row.PreviousEndUtcTicks, DateTimeKind.Utc), new(row.ProposedEndUtcTicks, DateTimeKind.Utc),
            row.Reason, row.RequestedAt);
}
