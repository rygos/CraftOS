using System.Globalization;
using CraftOS.Inventory.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory;

public sealed record ReceiptShare(Guid AccountId, long Sequence, decimal Quantity);

public sealed class ReceiptQueue
{
    private readonly List<ReceiptShare> layers = [];
    private int first;

    public IEnumerable<ReceiptShare> Remaining => layers.Skip(first);

    public void Add(IEnumerable<ReceiptShare> receipts)
    {
        foreach (var receipt in receipts)
        {
            if (receipt.Quantity <= 0 || receipt.Sequence < 1 || receipt.AccountId == Guid.Empty) throw Unavailable();
            layers.Add(receipt);
        }
    }

    public void RemoveOrigin(ReceiptShare share)
    {
        if (share.Quantity <= 0m) throw Invalid();
        var needed = share.Quantity;
        for (var index = first; index < layers.Count && needed > 0m; index++)
        {
            var layer = layers[index];
            if (layer.AccountId != share.AccountId || layer.Sequence != share.Sequence) continue;
            var used = Math.Min(needed, layer.Quantity);
            if (used == layer.Quantity) layers.RemoveAt(index--);
            else layers[index] = layer with { Quantity = layer.Quantity - used };
            needed -= used;
        }
        if (needed != 0m) throw Conflict();
    }

    public ReceiptShare[] Remove(decimal quantity, bool newest = false)
    {
        if (quantity <= 0) throw Invalid();
        var result = new List<ReceiptShare>();
        while (quantity > 0)
        {
            if (first == layers.Count) throw Conflict();
            var index = newest ? layers.Count - 1 : first;
            var receipt = layers[index];
            var used = Math.Min(quantity, receipt.Quantity);
            result.Add(receipt with { Quantity = used });
            if (used < receipt.Quantity) layers[index] = receipt with { Quantity = receipt.Quantity - used };
            else if (newest) layers.RemoveAt(index);
            else first++;
            quantity -= used;
        }
        return result.ToArray();
    }
}

public static class MovementRules
{
    public static string? Label(string? value) => value == null ? null : Text(value, 64).ToUpperInvariant();

    public static void CheckLabels(TrackingInfo? rule, string? serial, string? batch, decimal quantity)
    {
        if ((rule?.Serial == true) != (serial != null) || (rule?.Batch == true) != (batch != null)
            || serial != null && quantity != 1) throw Invalid();
    }

    public static decimal Cost(string? value)
    {
        var amount = Read(value);
        return amount <= 999999.999999m ? amount : throw Invalid();
    }

    public static string Money(decimal amount) =>
        decimal.Round(amount, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    public static decimal Quantity(string? value) => Read(value) is > 0 and var quantity ? quantity : throw Invalid();

    public static ReceiptShare[] ReturnShares(ReceiptShare[] shares, decimal prior, decimal quantity)
    {
        var queue = new ReceiptQueue();
        queue.Add(shares);
        if (prior > 0) queue.Remove(prior);
        return queue.Remove(quantity);
    }

    public static void Shape(PostStockEntry input)
    {
        if (input.RequestId == Guid.Empty || input.Sequence < 0 ||
            (input.Kind is "move" or "rest") != (input.Target != null) ||
            (input.Kind is "reverse" or "rest") != input.Against.HasValue || input.Against is <= 0 ||
            input.Kind == "rest" && (input.Order == null || input.Unit == null) ||
            input.Order != null && input.Kind is not ("out" or "rest" or "reverse") ||
            input.SupplierId.HasValue && input.Kind is not ("consign" or "take" or "return")) throw Invalid();
        if (input.Target?.Refill is { } refill &&
            (input.Kind != "move" || input.Unit == null || refill.Source <= 0 || refill.Target <= 0)) throw Invalid();
        if (input.Target is { } target && (target.AccountId == Guid.Empty ||
            target.PlaceId == Guid.Empty || target.Sequence < 0)) throw Invalid();
    }
}
