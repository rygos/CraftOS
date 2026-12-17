using CraftOS.CRM.Contracts.V1;

namespace CraftOS.FieldService;

public sealed record ServiceLocation(PropertyReference CustomerProperty, string SiteLabel);

public sealed class VisitSite(IPropertyReferenceReader directory)
{
    public async Task<ServiceLocation> ForVisit(Guid tenantId, Guid customerId, Guid propertyId, CancellationToken ct)
    {
        var source = await directory.Resolve(tenantId, customerId, propertyId, ct);
        return new(source, $"{source.PropertyNumber} · {source.PropertyName} · Kunde {source.CustomerNumber}");
    }
}
