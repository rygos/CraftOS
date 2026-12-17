using CraftOS.CRM.Contracts.V1;

namespace CraftOS.Sales;

public sealed record QuotationTarget(PropertyReference CustomerProperty, string Subject);

public sealed class QuotationSubject(IPropertyReferenceReader directory)
{
    public async Task<QuotationTarget> ForCustomer(Guid tenantId, Guid customerId, Guid propertyId, CancellationToken ct)
    {
        var source = await directory.Resolve(tenantId, customerId, propertyId, ct);
        return new(source, $"Angebot für {source.CustomerName} · {source.PropertyName} ({source.PropertyNumber})");
    }
}
