using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public static class ContractRules
{
    internal static CustomerException Invalid() => new(CustomerError.Invalid);
    internal static CustomerException Conflict() => new(CustomerError.Conflict);
    internal static CustomerException Forbidden() => new(CustomerError.Forbidden);
    internal static CustomerException Corrupt() => new(CustomerError.Unavailable);
    internal static string Hash(string content) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
    internal static string Digest(ChangeSheet sheet) => Hash(JsonSerializer.Serialize(sheet));
    internal static string Text(string? value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(char.IsControl)) throw Invalid();
        return value.Trim();
    }

    internal static decimal Number(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
    internal static string Money(decimal value) => value.ToString("F2", CultureInfo.InvariantCulture);

    internal static string Positive(string? input, bool money = true)
    {
        var value = ProjectAnalysis.Number(input, money);
        return Number(value) > 0m ? value : throw Invalid();
    }

    public static AgreedWork Work(ContractPosition[]? lines, DateOnly delivery, string currency)
    {
        if (delivery == default || lines is not { Length: > 0 and <= 200 }) throw Invalid();
        var rows = lines.Select(line => line == null ? throw Invalid() :
            new ContractPosition(Text(line.Name, 160), Positive(line.Quantity, false), Text(line.Unit, 16),
                Positive(line.Net))).ToArray();
        var net = rows.Sum(line => Number(line.Net));
        return new(rows, currency, ProjectAnalysis.Number(Money(net), true), delivery);
    }

    public static ChangeSheet Compare(Guid id, int number, OrderEntry order, string company, ContractVersion prior,
        ProposeChange input, decimal committed)
    {
        if (prior.Id != input.BaseId) throw Conflict();
        var after = Work(input.Lines, input.Delivery, prior.Work.Currency);
        if (Number(after.Net) < committed) throw Conflict();
        var before = prior.Work;
        if (before.Delivery == after.Delivery && before.Lines.SequenceEqual(after.Lines)) throw Invalid();
        return new(id, number, order.Number, order.Title, company, Text(input.Title, 160), Text(input.Reason, 1000),
            prior.Number, before, after, Money(Number(after.Net) - Number(before.Net)),
            after.Delivery.DayNumber - before.Delivery.DayNumber);
    }

    internal static string Operation(ContractAction data)
    {
        if (data.Revision < 0) throw Invalid();
        var variants = new (string Name, object? Value)[] {
            ("base", data.Base), ("draft", data.Draft), ("send", data.Send),
            ("withdraw", data.Withdraw), ("hold", data.Hold), ("guarantee", data.Guarantee),
            ("release", data.Release), ("receipt", data.Receipt), ("payout", data.Payout), ("return", data.Return)
        };
        var chosen = variants.Where(pair => pair.Value != null).ToArray();
        if (chosen.Length != 1) throw Invalid();
        return chosen[0].Name;
    }

    internal static void Authorize(ContractAccess access, string op)
    {
        var allowed = op switch
        {
            "read" => true,
            "base" or "draft" => access.Edit,
            "send" => access.Send,
            "withdraw" => access.Send || access.Edit,
            "hold" or "receipt" => access.Manage,
            "guarantee" => access.Manage && access.Deeds,
            "read_deed" => access.Deeds,
            "release" or "return" => access.Release,
            "payout" => access.Pay,
            _ => false
        };
        if (!allowed) throw Forbidden();
    }
}
