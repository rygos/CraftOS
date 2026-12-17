using CraftOS.CRM.Contracts.V1;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

internal static class AddressRules
{
    internal static string Kind(string? value) =>
        value is "billing" or "delivery" or "property" or "site" ? value : throw Invalid();

    internal static string Role(string? value) =>
        value is "principal" or "owner" or "recipient" ? value : throw Invalid();

    internal static CustomerAddress Location(Guid tenantId, Guid customerId, Guid id, long revision, AddressInput input)
    {
        if (input is null) throw Invalid();
        var country = Text(input.Country, 2);
        if (country is not { Length: 2 } || !country.All(char.IsAsciiLetter)) throw Invalid();
        return new(tenantId, customerId, id, Kind(input.Kind), Text(input.Street, 160) ?? throw Invalid(),
            Text(input.PostalCode, 20) ?? throw Invalid(), Text(input.City, 100) ?? throw Invalid(),
            country.ToUpperInvariant(), revision);
    }

    internal static void Validate(AddressChoice[]? addresses, PartyChoice[]? parties)
    {
        if (addresses is null or { Length: > 4 } || parties is null or { Length: > 3 }
            || addresses.Any(a => a is null || a.AddressId == Guid.Empty)
            || parties.Any(p => p is null || p.PartyId == Guid.Empty)
            || addresses.Select(a => Kind(a.Kind)).Distinct().Count() != addresses.Length
            || parties.Select(p => Role(p.Role)).Distinct().Count() != parties.Length)
            throw Invalid();
    }
}
