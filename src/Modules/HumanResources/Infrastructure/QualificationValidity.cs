namespace CraftOS.HumanResources;

internal readonly record struct QualificationWindow(Guid QualificationId, DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntilExclusive);

internal static class QualificationValidity
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    internal static QualificationWindow Window(Guid kind, DateOnly from, DateOnly through)
    {
        if (kind == Guid.Empty || from.Year < 2000 || through.Year > 2199 || from > through)
            throw CraftOS.Context.ModuleException.Invalid();
        // Berlin days may span 23 or 25 elapsed hours. Convert each local midnight separately.
        return new(kind, TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), Berlin),
            TimeZoneInfo.ConvertTimeToUtc(through.AddDays(1).ToDateTime(TimeOnly.MinValue), Berlin));
    }

    // The caller supplies normalized windows for one person in the selected tenant and company.
    internal static bool Covers(Guid required, DateTimeOffset start, DateTimeOffset endExclusive,
        IEnumerable<QualificationWindow> windows)
    {
        if (required == Guid.Empty || start >= endExclusive) return false;
        var coveredUntil = start;
        foreach (var window in windows.Where(w => w.QualificationId == required).OrderBy(w => w.ValidFrom))
        {
            if (window.ValidFrom > coveredUntil) return false;
            if (window.ValidUntilExclusive <= coveredUntil) continue;
            coveredUntil = window.ValidUntilExclusive;
            if (coveredUntil >= endExclusive) return true;
        }
        return false;
    }

    internal static bool MeetsRequirement(Guid? requiredQualificationId, DateTimeOffset at,
        IEnumerable<QualificationWindow> windows)
    {
        if (requiredQualificationId is not Guid id) return true;
        if (id == Guid.Empty) return false;

        return windows.Any(window => window.QualificationId == id &&
            window.ValidFrom <= at && at < window.ValidUntilExclusive);
    }
}
