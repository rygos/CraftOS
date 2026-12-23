using System.Collections.Immutable;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking.Contracts.V1;

namespace CraftOS.TimeTracking;

internal sealed record WorkDayEvaluation(WorkDayView View, IReadOnlyList<WarningBasis> Warnings);
internal readonly record struct WarningShift(TimesheetKey Key, long Version, Guid? CorrectionId)
{
    internal bool IsOtherSheetFor(WarningShift current) =>
        Key.TenantId == current.Key.TenantId && Key.CompanyId == current.Key.CompanyId &&
        Key.EmployeeId == current.Key.EmployeeId && Key.Id != current.Key.Id;
}

internal readonly record struct PreviousEnd(WarningShift Shift, DateTimeOffset End);
internal readonly record struct WarningModel(Guid AssignmentId, long AssignmentRevision, Guid ModelId, long ModelRevision);

// One value per actual warning. TimeWarning already contains its UTC bounds and exact actual/limit ticks.
internal sealed record WarningBasis(TimeWarning Warning, WarningShift Current, WarningShift? Previous,
    ImmutableArray<WarningModel> Models)
{
    // ImmutableArray's default equality compares storage. Compare the pinned revisions by value instead.
    public bool Equals(WarningBasis? other) => other is not null && Warning == other.Warning &&
        Current == other.Current && Previous == other.Previous && Models.AsSpan().SequenceEqual(other.Models.AsSpan());

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Warning);
        hash.Add(Current);
        hash.Add(Previous);
        foreach (var model in Models) hash.Add(model);
        return hash.ToHashCode();
    }

    internal static IEnumerable<WarningBasis> For(ShiftCheck check, WarningShift current, PreviousEnd? prior,
        AssignedWorkModel[] assigned)
    {
        if (check.Warnings.Count == 0) yield break;
        // The domain emits warnings only for an unambiguous whole shift with uniform rules.
        // The preceding shift contributes its effective end to rest, never its own model.
        var first = WorkingTimeDay.LocalDate(check.StartUtc);
        var last = WorkingTimeDay.LocalDate(check.EndUtc.AddTicks(-1));
        var models = assigned.Where(m => m.From <= last && (m.UntilExclusive is null || first < m.UntilExclusive))
            .OrderBy(m => m.From).ThenBy(m => m.AssignmentId)
            .Select(m => new WarningModel(m.AssignmentId, m.AssignmentRevision, m.ModelId, m.ModelRevision))
            .ToImmutableArray();
        foreach (var warning in check.Warnings)
        {
            WarningShift? previous = null;
            if (warning.Kind == TimeWarningKind.MinimumRest)
            {
                if (prior is not { } source || source.End != warning.StartUtc || !source.Shift.IsOtherSheetFor(current))
                    throw new InvalidOperationException("Der Ruhezeitwarnung fehlt die passende Vorgängerschicht.");
                previous = source.Shift;
            }
            yield return new(warning, current, previous, models);
        }
    }
}
