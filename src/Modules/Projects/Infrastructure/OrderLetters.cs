using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

public sealed partial class OrderRegister
{
    public Task<OrderConfirmation> Inspect(Guid tenantId, Guid customerId, Guid orderId, CancellationToken ct) =>
        Letter(tenantId, customerId, orderId, null, ct);

    public Task<OrderConfirmation> Issue(Guid tenantId, Guid customerId, Guid orderId, IssueConfirmation input,
        CancellationToken ct) => Letter(tenantId, customerId, orderId, input, ct);

    private static string Fingerprint(string content) =>
        System.Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    private static OrderLetter FromTerms(OrderEntry row, OrderTerms q) => new(row.Id, row.Number, row.OccurredAt,
        q.Company, q.Header, q.Recipient, q.Title, q.Language, q.Revision, q.Variant, q.Introduction, q.Currency, q.Net,
        q.Items.Select(i => new ConfirmationLine(i.Name, i.Quantity, i.Unit, i.UnitNet, i.Net, i.Package)).ToArray());

    private async Task<OrderConfirmation> Letter(Guid tenant, Guid customer, Guid order, IssueConfirmation? input,
        CancellationToken ct)
    {
        if (input is { Digest.Length: not 64 } or { Digest: null }) throw new CustomerException(CustomerError.Invalid);
        var (entry, companyName, linked, frozen) = await InScope(tenant, customer, false, async (scope, orders) =>
        {
            if (!scope.Rights.ReadAddresses || input != null && !scope.Rights.Activity.ConfirmOrders)
                throw new CustomerException(CustomerError.Forbidden);
            var row = await orders.SingleOrDefaultAsync(o => o.Id == order, ct)
                ?? throw new CustomerException(CustomerError.NotFound);
            return (View(row), scope.Companies.Single(c => c.Id == row.CompanyId).Name,
                await Origins(tenant, customer).AnyAsync(o => o.OrderId == order, ct),
                await Letters(tenant, customer, order).SingleOrDefaultAsync(ct));
        }, ct);

        OrderLetter? draft = null;
        if (linked) draft = FromTerms(entry, (await Basis(tenant, customer, order, ct)).Terms);
        else if (frozen == null)
        {
            var profile = await clients.Read(tenant, customer, ct);
            var addresses = await clients.Addresses(tenant, customer, ct);
            if (addresses.Revision != profile.Customer.Revision) throw new CustomerException(CustomerError.Conflict);
            var payment = addresses.Addresses.SingleOrDefault(i => i.Selected && i.Kind == "billing");
            var recipient = profile.Customer.Name;
            if (payment != null)
                recipient += $"\n{payment.Street}\n{payment.PostalCode} {payment.City}\n{payment.Country}";
            draft = new(entry.Id, entry.Number, entry.OccurredAt, companyName, companyName, recipient,
                entry.Title, "de", null, null, null, null, null, []);
        }

        return await customers.WithCustomer(tenant, customer, input != null, scope =>
        {
            var rights = scope.Rights.Activity;
            if (!rights.ReadOrders || !scope.Rights.ReadAddresses || linked && !rights.ReadOrderBasis ||
                input != null && !rights.ConfirmOrders || !scope.Companies.Any(c => c.Id == entry.CompanyId))
                throw new CustomerException(CustomerError.Forbidden);
            return Transaction<OrderConfirmation>(scope, input == null ? "read" : "confirm", async () =>
            {
                var existing = await Letters(tenant, customer, order).SingleOrDefaultAsync(ct);
                if (existing != null)
                {
                    if (input != null && existing.Digest != input.Digest) throw new CustomerException(CustomerError.Conflict);
                    if (Fingerprint(existing.Content) != existing.Digest || existing.CompanyId != entry.CompanyId)
                        throw new CustomerException(CustomerError.Unavailable);
                    var letter = JsonSerializer.Deserialize<OrderLetter>(existing.Content)
                        ?? throw new CustomerException(CustomerError.Unavailable);
                    if (letter.OrderId != entry.Id || letter.Number != entry.Number || letter.Title != entry.Title ||
                        linked != letter.QuoteRevision.HasValue || linked && JsonSerializer.Serialize(draft) != existing.Content)
                        throw new CustomerException(CustomerError.Unavailable);
                    return new(letter, existing.Digest, existing.OccurredAt, existing.ActorId, false, rights.SendOrderConfirmations);
                }
                if (draft == null) throw new CustomerException(CustomerError.Unavailable);
                var content = JsonSerializer.Serialize(draft);
                var digest = Fingerprint(content);
                if (input == null) return new(draft, digest, null, null, rights.ConfirmOrders, false);
                if (content.Length > 1048576) throw new CustomerException(CustomerError.Invalid);
                if (input.Digest != digest) throw new CustomerException(CustomerError.Conflict);
                var now = clock.GetUtcNow().UtcDateTime;
                _ = printer.Print(draft, now);
                var row = new SavedLetter(tenant, order, entry.CompanyId, customer, scope.ActorId, now, content, digest);
                db.Add(row);
                await db.SaveChangesAsync(ct);
                await db.Entry(row).ReloadAsync(ct);
                return new(draft, digest, row.OccurredAt, row.ActorId, false, rights.SendOrderConfirmations);
            }, ct, input == null ? null : entry.CompanyId);
        }, ct);
    }

    private IQueryable<SavedLetter> Letters(Guid tenant, Guid customer, Guid order) =>
        db.Set<SavedLetter>().AsNoTracking().Where(s => s.TenantId == tenant && s.CustomerId == customer && s.OrderId == order);
}
