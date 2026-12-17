using System.Net.Mail;
using CraftOS.CRM.Contracts.V1;

namespace CraftOS.CRM;

internal static class CustomerRules
{
    internal static string Name(string? value) => Text(value, 160) ?? throw Invalid();

    internal static string? Text(string? value, int limit)
    {
        if (value is null) return null;
        if (value.Any(char.IsControl) || value.Length > limit) throw Invalid();
        return value.Trim() is { Length: > 0 } clean ? clean : null;
    }

    internal static string Number(string? value)
    {
        var number = Text(value, 32) ?? throw Invalid();
        if (!char.IsAsciiLetterOrDigit(number[0]) ||
            number.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_'))) throw Invalid();
        return number.ToUpperInvariant();
    }

    internal static string Kind(string? value) =>
        value is "private" or "business" or "prospect" ? value : throw Invalid();

    internal static Contact Person(Guid tenantId, Guid id, long revision, string? name, string? email, string? phone)
    {
        var address = Text(email, 254);
        if (address is not null && (!MailAddress.TryCreate(address, out var mail) || mail.Address != address))
            throw Invalid();
        var digits = Text(phone, 50);
        if (digits is not null && (!digits.Any(char.IsAsciiDigit) ||
            digits.Any(c => !char.IsAsciiDigit(c) && !" +()-/.".Contains(c)))) throw Invalid();
        return new(tenantId, id, Name(name), address, digits, revision);
    }

    internal static Guid[] References(ContactInput[] contacts)
    {
        if (contacts.Length > 32 || contacts.Any(c => c is null || c.Id == Guid.Empty ||
            (c.Id.HasValue && (c.Name is not null || c.Email is not null || c.Phone is not null)))) throw Invalid();
        var ids = contacts.Where(c => c.Id.HasValue).Select(c => c.Id!.Value).ToArray();
        if (ids.Distinct().Count() != ids.Length) throw Invalid();
        return ids;
    }

    internal static CustomerException Invalid() => new(CustomerError.Invalid);
}
