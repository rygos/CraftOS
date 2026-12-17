using CraftOS.CRM.Contracts.V1;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

internal static class PropertyRules
{
    internal static string NodeKind(string? requested, string? parent) => (requested, parent) switch
    {
        ("building", null) => "building",
        ("floor", "building") => "floor",
        ("room", "floor") => "room",
        _ => throw Invalid()
    };

    internal static string Role(string? requested) =>
        requested is "owner" or "tenant" or "manager" ? requested : throw Invalid();

    internal static void CheckChange(PropertyAssignment? prior, Guid? next, DateOnly since)
    {
        if (next == Guid.Empty || since == DateOnly.MinValue || since > DateOnly.FromDateTime(DateTime.UtcNow))
            throw Invalid();
        if (prior is { Until: null })
        {
            if (since <= prior.Since || prior.CustomerId == next) throw new CustomerException(CustomerError.Conflict);
        }
        else if (next is null || (prior?.Until is DateOnly end && end > since))
            throw new CustomerException(CustomerError.Conflict);
    }
}
