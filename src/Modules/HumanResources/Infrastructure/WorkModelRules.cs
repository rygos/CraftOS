using CraftOS.HumanResources.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.HumanResources;

// Each revision is a new row. Only an explicit assignment revision can change a person's pinned model.
internal sealed record WorkModel(Guid TenantId, Guid CompanyId, Guid Id, long Revision, string Name,
    int Monday, int Tuesday, int Wednesday, int Thursday, int Friday, int Saturday, int Sunday,
    bool CreditWork, bool CreditTravel, bool CreditBreak, int MaximumShiftMinutes, int MinimumRestMinutes,
    Guid ActorId, Guid ActorMembershipId, DateTime OccurredAt)
{
    internal WorkModelInput Details() => new(Name,
        new(Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday),
        CreditWork, CreditTravel, CreditBreak, MaximumShiftMinutes, MinimumRestMinutes);
}

internal sealed record WorkAssignment(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid Id, long Revision,
    Guid ModelId, long ModelRevision, DateOnly From, DateOnly? UntilExclusive, bool Revoked,
    Guid ActorId, Guid ActorMembershipId, DateTime OccurredAt)
{
    internal WorkAssignmentInput Details() => new(ModelId, ModelRevision, From, UntilExclusive);
}

internal static class WorkModelRules
{
    internal static WorkModelInput Validate(WorkModelInput? input)
    {
        if (input?.Targets is not { } week || Enum.GetValues<DayOfWeek>().Any(d => week.For(d) is < 0 or > 1440) ||
            !input.CreditWork && !input.CreditTravel && !input.CreditBreak ||
            input.MaximumShiftMinutes <= 0 || input.MinimumRestMinutes <= 0) throw Invalid();
        return input with { Name = EmployeeRules.Text(input.Name, 90) };
    }

    internal static long Next(long expected, long current)
    {
        if (expected <= 0) throw Invalid();
        if (expected != current || current == long.MaxValue) throw Conflict();
        return current + 1;
    }

    // 'other' contains the latest revision per other assignment of the same employee under the HR lock.
    internal static WorkAssignmentInput Validate(WorkAssignmentInput? input, IEnumerable<WorkAssignmentVersion> other)
    {
        if (input is null || input.ModelId == Guid.Empty || input.ModelRevision <= 0 ||
            input.From.Year is < 2000 or > 2199 || input.UntilExclusive > new DateOnly(2200, 1, 1) ||
            input.UntilExclusive <= input.From) throw Invalid();
        if (other.Any(a => !a.Revoked &&
            (input.UntilExclusive == null || a.Details.From < input.UntilExclusive) &&
            (a.Details.UntilExclusive == null || input.From < a.Details.UntilExclusive))) throw Conflict();
        return input;
    }
}
