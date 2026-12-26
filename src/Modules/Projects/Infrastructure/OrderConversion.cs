using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using CraftOS.Sales.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

public sealed partial class OrderRegister : IOrderConversion
{
    private static OrderTerms Terms(AcceptedOffer q) =>
        new(q.Id, q.Revision, q.AcceptanceId, q.ReleaseId, q.AcceptedAt, q.Digest, q.CompanyId, q.Company,
            q.Header, q.Customer.Id, q.Customer.Revision, q.Customer.Number, q.Customer.Name,
            q.Customer.Addresses.Select(a => new OrderAddress(a.Id, a.Kind, a.Street, a.PostalCode, a.City, a.Country))
                .ToArray(), q.Recipient, q.Title, q.Introduction, q.Language, q.Issued, q.ValidUntil, q.VariantId,
            q.Variant, q.Currency, q.Net, q.Selected.Select(i =>
                new OrderItem(i.Id, i.Kind, i.Group, i.Name, i.Quantity, i.Unit, i.UnitNet, i.Net, i.Package)).ToArray(),
            q.Packages.Select(p => new OrderPackage(p.Name, p.Net)).ToArray());

    public Task<ConversionResult> Prepare(Guid tenantId, Guid companyId, Guid quoteId, long revision, CancellationToken ct) =>
        Resolve(tenantId, companyId, quoteId, revision, null, ct);

    public Task<ConversionResult> Convert(Guid tenantId, Guid quoteId, ConvertQuote input, CancellationToken ct)
    {
        if (input.AcceptanceId == Guid.Empty) throw new CustomerException(CustomerError.Invalid);
        return Resolve(tenantId, input.CompanyId, quoteId, input.Revision, input, ct);
    }

    private IQueryable<OrderOrigin> Origins(Guid tenant, Guid customer) =>
        db.Set<OrderOrigin>().AsNoTracking().Where(o => o.TenantId == tenant && o.CustomerId == customer);

    public async Task<ConversionResult> Basis(Guid tenantId, Guid customerId, Guid orderId, CancellationToken ct)
    {
        var origin = await InScope(tenantId, customerId, false, async (scope, orders) =>
        {
            if (!scope.Rights.Activity.ReadOrderBasis) throw new CustomerException(CustomerError.Forbidden);
            if (!await orders.AnyAsync(row => row.Id == orderId, ct)) throw new CustomerException(CustomerError.NotFound);
            return await Origins(tenantId, customerId).SingleOrDefaultAsync(o => o.OrderId == orderId, ct)
                ?? throw new CustomerException(CustomerError.NotFound);
        }, ct);
        var result = await Prepare(tenantId, origin.CompanyId, origin.QuoteId, origin.Revision, ct);
        if (result.Order?.Id != orderId) throw new CustomerException(CustomerError.Unavailable);
        return result;
    }

    private async Task<ConversionResult> Resolve(Guid tenant, Guid company, Guid quote, long revision,
        ConvertQuote? input, CancellationToken ct)
    {
        if (revision < 1 || company == Guid.Empty || quote == Guid.Empty) throw new CustomerException(CustomerError.Invalid);
        var acceptance = input?.AcceptanceId;
        var number = OrderNumbers.Manual(input?.Number);
        var source = await offers.OrderSource(tenant, company, quote, revision, ct);
        if (source.TenantId != tenant || source.CompanyId != company || source.Id != quote || source.Revision != revision ||
            acceptance.HasValue && acceptance != source.AcceptanceId) throw new CustomerException(CustomerError.Conflict);
        var terms = Terms(source);
        var customer = terms.CustomerId;
        return await InScope<ConversionResult>(tenant, customer, acceptance.HasValue, async (scope, orders) =>
        {
            if (!scope.Rights.Activity.ReadOrderBasis || !scope.Companies.Any(c => c.Id == company))
                throw new CustomerException(CustomerError.Forbidden);
            var prior = await Origins(tenant, customer)
                .SingleOrDefaultAsync(o => o.CompanyId == company && o.QuoteId == quote && o.Revision == revision, ct);
            if (prior is not null)
            {
                if (prior != Link(tenant, prior.OrderId, terms, prior.Sequence))
                    throw new CustomerException(CustomerError.Unavailable);
                var existing = await orders.SingleAsync(row => row.Id == prior.OrderId, ct);
                if (input != null && (prior.Sequence.HasValue ? number != null : number != existing.Number))
                    throw new CustomerException(CustomerError.Conflict);
                return new(terms, View(existing) with { FromQuote = true }, existing.ActorId, false);
            }
            if (input == null)
            {
                var series = await CurrentSeries(tenant, company, ct);
                var editable = scope.Rights.Activity.EditOrders;
                var exhausted = editable && series?.Mode != "manual" &&
                    (await NextNumber(tenant, company, series, clock.GetUtcNow().UtcDateTime, ct)).Number == null;
                return new(terms, null, null, editable && !exhausted, OrderMode(series), series?.Revision ?? 0, exhausted);
            }
            var (row, sequence) = await Allocate(scope, company, customer, terms.Title, null, number,
                input.SeriesRevision, true, ct);
            await db.SaveChangesAsync(ct);
            db.Add(Link(tenant, row.Id, terms, sequence));
            await db.SaveChangesAsync(ct);
            await db.Entry(row).ReloadAsync(ct);
            return new(terms, View(row) with { FromQuote = true }, row.ActorId, false);
        }, ct, allocation: acceptance.HasValue ? company : null);
    }

    private static OrderOrigin Link(Guid tenant, Guid order, OrderTerms q, long? sequence) =>
        new(tenant, order, q.CompanyId, q.CustomerId, q.QuoteId, q.Revision, q.AcceptanceId, q.ReleaseId,
            q.VariantId, q.AcceptedAt, q.Digest, q.Currency, q.Net, sequence);
}
