using CraftOS.Inventory.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory;

public static class WarehouseRules
{
    public static string? Assignment(string? kind, string? value) => kind switch
    {
        "main" or "outside" when string.IsNullOrWhiteSpace(value) => null,
        "vehicle" or "site" => Text(value, 120),
        _ => throw Invalid()
    };

    public static string Access(string? value) => value is "none" or "read" or "book" ? value : throw Invalid();

    public static void CheckRevision(long revision, long current)
    {
        if (revision < 0) throw Invalid();
        if (revision != current) throw Conflict();
    }

    public static (string? Reference, string? Information) SafetyDetails(DescribeHazard input)
    {
        if (string.IsNullOrWhiteSpace(input.Reference) && string.IsNullOrWhiteSpace(input.Information)) return (null, null);
        var information = input.Information?.Replace("\r\n", "\n").Replace('\r', '\n');
        if (string.IsNullOrWhiteSpace(information) || information.Length > 1200 ||
            information.Any(c => char.IsControl(c) && c != '\n')) throw Invalid();
        return (Text(input.Reference, 160), information.Trim().Normalize());
    }

    public static void CheckRelease(HazardInfo current, DecideSafety input)
    {
        CheckRevision(input.Revision, current.Revision);
        if (!input.Approve.HasValue || current.Approved == input.Approve) throw Invalid();
        if (input.Approve.Value && (current.Information == null || current.Reference == null)) throw Conflict();
    }

    public static decimal QuantityChange(PostStockEntry input)
    {
        if (input.Kind is "in" or "out" && input.SupplierId == null) return Delta(input);
        if (input.Kind is not ("consign" or "take" or "return") ||
            input.SupplierId is not Guid supplier || supplier == Guid.Empty || !input.PlaceId.HasValue) throw Invalid();
        return Delta(input with { Kind = input.Kind == "return" ? "out" : "in" });
    }

    public static void CheckPosition(string kind, decimal delta, decimal own, decimal consigned, decimal available,
        decimal total)
    {
        if (kind is "consign" or "return" or "take")
        {
            var left = consigned + (kind == "take" ? -delta : delta);
            if (left is < 0 or > Maximum) throw Conflict();
        }
        if (kind is "in" or "out" or "take" && (own + delta < 0 || available + delta < 0 || total + delta > Maximum))
            throw Conflict();
    }
}
