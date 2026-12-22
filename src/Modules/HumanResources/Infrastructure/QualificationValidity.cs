namespace CraftOS.HumanResources;

internal readonly record struct QualificationWindow(Guid QualificationId, DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntilExclusive);

internal static class QualificationValidity
{
    // The caller supplies normalized windows for one person in the selected tenant and company.
    internal static bool MeetsRequirement(Guid? requiredQualificationId, DateTimeOffset at,
        IEnumerable<QualificationWindow> windows)
    {
        if (requiredQualificationId is not Guid id) return true;
        if (id == Guid.Empty) return false;

        return windows.Any(window => window.QualificationId == id &&
            window.ValidFrom <= at && at < window.ValidUntilExclusive);
    }
}
