using CraftOS.HumanResources.Contracts.V1;

namespace CraftOS.HumanResources;

internal static class WorkModelSelection
{
    // Always select the head before filtering by date or revocation. Old assignments cannot reappear.
    internal static IQueryable<WorkAssignment> Current(IQueryable<WorkAssignment> history, Guid tenant,
        Guid company, Guid employee)
    {
        var own = history.Where(a => a.TenantId == tenant && a.CompanyId == company && a.EmployeeId == employee);
        return own.Where(a => !own.Any(v => v.Id == a.Id && v.Revision > a.Revision));
    }

    // Include rules for the whole of each shift, but just the target for the one day being reported.
    internal static IQueryable<AssignedWorkModel> Overlapping(IQueryable<WorkAssignment> history,
        IQueryable<WorkModel> models, Guid tenant, Guid company, Guid employee,
        DateOnly day, DateOnly first, DateOnly last)
    {
        var weekday = day.DayOfWeek;
        return from a in Current(history, tenant, company, employee)
               where !a.Revoked && a.From <= last && (a.UntilExclusive == null || first < a.UntilExclusive)
               join m in models on new { a.TenantId, a.CompanyId, a.ModelId, a.ModelRevision }
                   equals new { m.TenantId, m.CompanyId, ModelId = m.Id, ModelRevision = m.Revision }
               orderby a.From, a.Id
               select new AssignedWorkModel(a.Id, a.Revision, a.From, a.UntilExclusive, m.Id, m.Revision,
                   m.Name, new WeekTargets(m.Monday, m.Tuesday, m.Wednesday, m.Thursday,
                       m.Friday, m.Saturday, m.Sunday).For(weekday),
                   m.CreditWork, m.CreditTravel, m.CreditBreak, m.MaximumShiftMinutes, m.MinimumRestMinutes);
    }
}
