using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Tenancy;

internal static class Jurisdictions
{
    // An edition is immutable. New evidence or a different rule requires a new version.
    private static readonly RuleVersion Germany = new("DE", "DE-REGEL-2026.1", new(2026, 1, 1), new(2026, 12, 31),
        1900, "EUR", "UStG-12-1/2026-12-17", "pending", "Interner Rechenbeleg zum deutschen Regelsteuersatz");

    private static readonly RuleVersion Reference = new("XZ", "XZ-TEST-2026.1", new(2026, 1, 1), new(2026, 6, 30),
        1250, "EUR", "P01-11/XZ-A", "synthetic", "Synthetische Prüfung, erstes Halbjahr");
    private static readonly RuleVersion ReferenceNext = new("XZ", "XZ-TEST-2026.2", new(2026, 7, 1), new(2026, 12, 31),
        1500, "EUR", "P01-11/XZ-B", "synthetic", "Synthetische Prüfung, zweites Halbjahr");

    internal static RuleVersion[] Available(bool synthetic) =>
        synthetic ? [Germany, Reference, ReferenceNext] : [Germany];

    internal static RuleVersion Select(bool synthetic, string? version, DateOnly? date = null) =>
        Available(synthetic).SingleOrDefault(p => p.Version == version && (date is null || date >= p.From && date <= p.Until))
            ?? throw new TenantException(Reason.Invalid);
}
