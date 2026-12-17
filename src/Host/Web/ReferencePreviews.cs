using CraftOS.Api;
using CraftOS.FieldService;
using CraftOS.Sales;

namespace CraftOS.Host;

internal sealed class ReferencePreviews(QuotationSubject quotations, VisitSite visits) : IReferencePreviews
{
    public async Task<ReferencePreview> Quotation(Guid tenantId, ReferenceInput input, CancellationToken ct)
    {
        var target = await quotations.ForCustomer(tenantId, input.CustomerId, input.PropertyId, ct);
        return new(target.Subject, target.CustomerProperty);
    }

    public async Task<ReferencePreview> Visit(Guid tenantId, ReferenceInput input, CancellationToken ct)
    {
        var site = await visits.ForVisit(tenantId, input.CustomerId, input.PropertyId, ct);
        return new(site.SiteLabel, site.CustomerProperty);
    }
}
