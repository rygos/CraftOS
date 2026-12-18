using System.Globalization;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing;

public static class PurchaseRules
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private const decimal Maximum = 999_999_999_999.99m;

    private static decimal Value(string? input, int digits, decimal maximum)
    {
        if (input is not { Length: > 0 and <= 24 } || input[0] == '.' || input[^1] == '.' ||
            input.Any(c => !char.IsAsciiDigit(c) && c != '.') ||
            input.IndexOf('.') is var dot && dot >= 0 && input.Length - dot - 1 > digits ||
            !decimal.TryParse(input, NumberStyles.AllowDecimalPoint, Culture, out var value) ||
            value <= 0m || value > maximum) throw Invalid();
        return value;
    }

    private static string Price(decimal amount) => amount.ToString("0.00", Culture);
    public static string Money(string? amount) => Price(Value(amount, 2, Maximum));
    public static string Quantity(string? amount) => Value(amount, 6, 999_999_999.999999m).ToString("0.######", Culture);
    public static string? Note(string? note) => note is null ? null : Text(note, 500);

    public static AddDemand Normalize(AddDemand request)
    {
        if (request.RequestId == Guid.Empty || request.SupplierId == Guid.Empty || request.VariantId == Guid.Empty ||
            (request.Project is null) == (request.Warehouse is null)) throw Invalid();
        var project = request.Project;
        var planned = project?.PlanId is not null;
        if (project is not null && (project.CustomerId == Guid.Empty || project.ProjectId == Guid.Empty ||
            project.PlanId == Guid.Empty || planned != project.ProjectRevision.HasValue || project.ProjectRevision < 1) ||
            request.ReleasePlan != planned || planned && (request.Unit is not null || request.Quantity is not null))
            throw Invalid();
        var unit = planned ? null : Text(request.Unit, 16).ToUpperInvariant();
        if (unit == "EUR") throw Invalid();
        return request with
        {
            Warehouse = request.Warehouse is null ? null : Number(request.Warehouse),
            SupplierItem = Number(request.SupplierItem),
            UnitNet = Money(request.UnitNet),
            NeededBy = Date(request.NeededBy),
            Unit = unit,
            Quantity = planned ? null : Quantity(request.Quantity)
        };
    }

    public static DemandItem Article(SupplyItem item, Guid? variantId)
    {
        var variant = item.Variants.SingleOrDefault(v => v.Id == variantId);
        if (variant is null && (variantId.HasValue || item.Variants.Length != 0)) throw Invalid();
        return new(item.Id, item.Number, item.Name, item.SupplierNumber, variant);
    }

    public static bool Matches(DemandLine line, AddDemand input) =>
        line.StockSource is null && line.ShopSource is null && line.SupplierId == input.SupplierId && line.Article.SupplierItem == input.SupplierItem &&
        line.Article.Variant?.Id == input.VariantId && line.UnitNet == input.UnitNet && line.NeededBy == input.NeededBy &&
        line.Warehouse == input.Warehouse && line.Project?.ProjectId == input.Project?.ProjectId &&
        line.Project?.CustomerId == input.Project?.CustomerId && line.Plan?.Id == input.Project?.PlanId &&
        line.PlanRevision == input.Project?.ProjectRevision &&
        (line.Plan is not null || line.Quantity == input.Quantity && line.Unit == input.Unit);

    public static string LineNet(string quantity, string unitNet, string? discount)
    {
        var basis = Value(quantity, 6, 999_999_999.999999m) * Value(unitNet, 2, Maximum);
        var rate = discount is null ? 0m : decimal.Parse(discount, Culture);
        var amount = decimal.Round(basis * (100m - rate) / 100m, 2, MidpointRounding.AwayFromZero);
        return amount is > 0m and <= Maximum ? Price(amount) : throw Invalid();
    }

    public static PurchaseVersion Compose(long revision, DateOnly orderDate, string? note, PurchaseParty supplier,
        PurchaseDiscount? agreement, DemandLine[] demands)
    {
        Date(orderDate);
        if (demands.Length is < 1 or > 100 || demands.DistinctBy(d => d.Id).Count() != demands.Length ||
            demands.Any(d => d.SupplierId != supplier.Id || d.NeededBy < orderDate)) throw Invalid();
        var lines = demands.Select((d, index) => new PurchaseLine(index + 1, d,
            d.ShopSource is { } shop ? CartRules.Net(d.Quantity, shop.NetPrice, shop.PriceBasis)
                : LineNet(d.Quantity, d.UnitNet, agreement?.Discount))).ToArray();
        var total = lines.Sum(line => decimal.Parse(line.Net, Culture));
        if (total > Maximum) throw Invalid();
        var kind = demands.Length > 1 ? "combined" : demands[0].Project is null ? "stock" : "project";
        return new(revision, orderDate, kind, Note(note), supplier, agreement, lines, Price(total), "EUR");
    }

    public static void CheckApproval(PurchaseFile file, ApprovePurchase input)
    {
        var version = file.Versions[0];
        var latest = file.Events[0];
        if (latest.Status != "draft" || input.Sequence != latest.Sequence || input.Revision != version.Revision ||
            Money(input.Net) != version.Net) throw Conflict();
        if (!file.Rights.Approve || !file.Rights.Unlimited &&
            (file.Limit is null || decimal.Parse(version.Net, Culture) > decimal.Parse(file.Limit.Amount, Culture)))
            throw Forbidden();
    }
}
