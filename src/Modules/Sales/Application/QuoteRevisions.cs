using CraftOS.Sales.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Sales.CostMath;

namespace CraftOS.Sales;

public static class QuoteRevisions
{
    public static QuoteView Apply(QuoteView source, ReviseQuote input, Guid actor, DateTime now,
        QuoteLayout? german = null, QuoteLayout? english = null)
    {
        if (input.CompanyId != source.CompanyId) throw Missing();
        if (source.Revision != input.BaseRevision) throw Conflict();
        var issued = input.Letters?.Issued ?? source.Issued;
        if (input.RequestId == Guid.Empty || actor == Guid.Empty || issued < source.Issued ||
            input.ValidUntil < issued || input.Changes is not { Length: <= 120 } ||
            (input.Letters is null) != (german is null) ||
            (input.Letters is null && english != null) ||
            (input.Letters != null && (source.English is null) != (english is null))) throw Invalid();
        Label(input.Reason, 240);

        var changes = new Dictionary<Guid, QuoteAdjustment>();
        foreach (var change in input.Changes)
            if (change is null || !changes.TryAdd(change.ItemId, change)) throw Invalid();

        var changed = input.ValidUntil != source.ValidUntil || issued != source.Issued ||
            german != null && (german != source.German || english != source.English);

        QuoteItem Update(QuoteItem item)
        {
            if (!changes.Remove(item.Id, out var adjustment)) return item;
            if (item.EstimateId != null && (adjustment.UnitNet != null || adjustment.Quantity != null) ||
                item.Assembly != null && adjustment.Quantity != null) throw Invalid();
            var quantity = adjustment.Quantity is null ? decimal.Parse(item.Quantity, Numeric) : Positive(adjustment.Quantity, 6);
            var price = adjustment.UnitNet is null ? decimal.Parse(item.UnitNet, Numeric) : Positive(adjustment.UnitNet);
            var net = QuoteRules.LineNet(quantity, price);
            var updated = item with
            {
                Selected = adjustment.Selected, Quantity = Text(quantity), UnitNet = Text(price), Net = net
            };
            changed |= item != updated;
            return updated;
        }

        var variants = source.Variants.Select(v => QuoteRules.Variant(v.Name, v.EnglishName,
            v.Items.Select(Update).ToArray()) with { Id = v.Id }).ToArray();
        if (!changed || changes.Count != 0) throw Invalid();
        return source with
        {
            Revision = checked(source.Revision + 1), ActorId = actor, OccurredAt = now, Issued = issued,
            ValidUntil = input.ValidUntil, Variants = variants, German = german ?? source.German,
            English = english ?? source.English,
            AcceptedRevision = input.InternalFollowUp ? source.Revision : source.AcceptedRevision
        };
    }
}
