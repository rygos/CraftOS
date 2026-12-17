using System.Globalization;
using CraftOS.CRM.Contracts.V1;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

internal static class SalesRules
{
    internal static DateOnly Date(DateOnly value) =>
        value.Year is >= 1900 and <= 9998 ? value : throw Invalid();

    internal static string Currency(string? value)
    {
        if (value is not { Length: 3 } || !value.All(char.IsAsciiLetter)) throw Invalid();
        return value.ToUpperInvariant();
    }

    internal static decimal Price(string? value)
    {
        if (value is not { Length: > 0 and <= 19 } || !char.IsAsciiDigit(value[0]) ||
            !char.IsAsciiDigit(value[^1]) || (value.IndexOf('.') is >= 0 and var position && value.Length - position > 5) ||
            !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ||
            amount >= 100_000_000_000_000m)
            throw Invalid();
        return amount;
    }

    internal static CustomerRate Rate(Guid tenantId, Guid? customerId, Guid? groupId, NewRate input)
    {
        if (customerId.HasValue == groupId.HasValue || customerId == Guid.Empty || groupId == Guid.Empty ||
            input.DiscountBps is < 0 or > 10000 || (input.Until is DateOnly until && Date(until) <= input.Since))
            throw Invalid();
        return new(tenantId, Guid.CreateVersion7(), customerId, groupId, Number(input.Code), Currency(input.Currency),
            Price(input.Amount), input.DiscountBps, Date(input.Since), input.Until);
    }

    internal static Opportunity Advance(Opportunity current, MoveLead input)
    {
        if (current.Revision != input.Revision) throw new CustomerException(CustomerError.Conflict);
        var stage = input.Stage;
        var terminal = stage is "won" or "lost";
        var qualifies = current.Stage == "new" && stage == "qualified";
        var valid = current.Stage switch
        {
            "new" => stage is "new" or "qualified" or "lost",
            "qualified" => stage is "qualified" or "proposal" or "lost",
            "proposal" => stage is "proposal" or "won" or "lost",
            _ => false
        };
        if (!valid || terminal != (input.FollowUp is null) || (!qualifies && input.Qualification is not null) ||
            (stage == current.Stage && current.FollowUp == input.FollowUp)) throw Invalid();
        if (input.FollowUp is DateOnly next) Date(next);
        var qualification = qualifies ? Text(input.Qualification, 500) ?? throw Invalid() : current.Qualification;
        return current with
        {
            Stage = stage!, Qualification = qualification, FollowUp = input.FollowUp, Revision = current.Revision + 1
        };
    }
}
