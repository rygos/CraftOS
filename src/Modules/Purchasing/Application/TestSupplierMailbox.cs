using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Purchasing;

public sealed class TestSupplierMailbox(bool enabled)
{
    public bool Enabled => enabled;

    public PurchaseTransmission Prepare(PurchaseFile file, SendPurchase input, DateTime now,
        OrderFormat? format = null)
    {
        var current = file.Versions[0];
        if (!Enabled || !file.Rights.Send || !file.Rights.TestEnabled) throw Forbidden();
        if (!input.Confirmed) throw Invalid();
        if (file.Events[0].Status != "approved" || input.Sequence != file.Events[0].Sequence ||
            current.Revision != input.Revision || current.Supplier.Id != input.SupplierId ||
            file.Transmission is not null) throw Conflict();
        if (format != null && (!file.Rights.TestSupplier || input.TestLostReceipt)) throw Forbidden();
        var reference = (format == null ? "TEST-" : "EDI") + Guid.NewGuid().ToString("N").ToUpperInvariant();
        var recipient = "test/" + file.CompanyId.ToString("N") + "/" + current.Supplier.Id.ToString("N");
        var shopPrices = current.Lines.Any(line => line.Demand.ShopSource != null);
        var payload = format?.Write(current, reference, now) ?? JsonSerializer.Serialize(new
        {
            schema = "craftos.purchase.v1", reference, recipient, order = file.Number, revision = current.Revision,
            supplier = current.Supplier.Number, date = current.OrderDate, currency = current.Currency,
            agreement = current.Agreement?.Reference, discount = shopPrices ? null : current.Agreement?.Discount, net = current.Net,
            lines = current.Lines.Select(line => new
            {
                position = line.Position, article = line.Demand.Article.SupplierItem,
                variant = line.Demand.Article.Variant?.Code, quantity = line.Demand.Quantity, unit = line.Demand.Unit,
                unitNet = line.Demand.UnitNet, net = line.Net, neededBy = line.Demand.NeededBy,
                discount = line.Demand.ShopSource == null ? current.Agreement?.Discount : null,
                shopNet = line.Demand.ShopSource?.NetPrice, priceBasis = line.Demand.ShopSource?.PriceBasis
            })
        });
        return new(reference, current.Revision, recipient, Digest(payload), payload, now);
    }

    private static string Digest(string payload) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));

    public void Match(PurchaseFile file, long sequence, long revision, Guid supplier, string? reference, string status)
    {
        if (!Enabled || !file.Rights.TestEnabled) throw Forbidden();
        var envelope = file.Transmission ?? throw Conflict();
        if (file.Events[0].Status != status || file.Events[0].Sequence != sequence ||
            file.Versions[0].Supplier.Id != supplier || file.Versions[0].Revision != revision ||
            envelope.Revision != revision || envelope.Reference != reference ||
            envelope.Recipient != "test/" + file.CompanyId.ToString("N") + "/" + supplier.ToString("N") ||
            envelope.Digest != Digest(envelope.Payload)) throw Conflict();
    }
}
