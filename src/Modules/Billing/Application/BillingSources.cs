using CraftOS.Billing.Contracts.V1;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing;

public sealed class BillingSources(ICustomers customers, IOrderContracts orders, IOrderConversion conversions)
{
    private async Task<(CustomerSummary Customer, AddressBookView Book)> Customer(Guid tenant, Guid id, CancellationToken ct)
    {
        var customer = (await customers.Read(tenant, id, ct)).Customer;
        var book = await customers.Addresses(tenant, id, ct);
        if (customer.Id != id || book.CustomerId != id || customer.Archived || customer.Kind == "prospect" ||
            customer.Revision != book.Revision) throw Conflict();
        return (customer, book);
    }

    public async Task<BillParty> Party(Guid tenant, Guid id, CancellationToken ct)
    {
        var original = await Customer(tenant, id, ct);
        var link = original.Book.Parties.SingleOrDefault(p => p.Role == "recipient");
        if (link is { Archived: true }) throw Conflict();
        var (recipient, book) = link == null || link.PartyId == id
            ? original : await Customer(tenant, link.PartyId, ct);
        var address = book.Addresses.SingleOrDefault(a => a.Kind == "billing" && a.Selected) ?? throw Invalid();
        return new(id, original.Customer.Revision, recipient.Id, recipient.Revision, recipient.Number,
            InvoiceRules.Text(recipient.Name, 160), recipient.Kind, address.Id,
            InvoiceRules.Address(address.Street, address.PostalCode, address.City, address.Country));
    }

    public async Task<BillParty?> DeliveryParty(Guid tenant, Guid id, CancellationToken ct)
    {
        try { return await Party(tenant, id, ct); }
        catch (CustomerException e) when (e.Error is CustomerError.NotFound or CustomerError.Conflict or CustomerError.Invalid)
        {
            return null;
        }
        catch (Context.ModuleException e) when (e.Failure is Context.Failure.Invalid or Context.Failure.Conflict)
        {
            return null;
        }
    }

    // Bind the verified acceptance pins and the current billable contract, not just the recipient.
    public sealed record DraftObservation(OrderEntry Linked, Guid AcceptanceId, Guid ReleaseId, Guid VariantId,
        DateTime AcceptedAt, string Digest, BillableOrder Order, BillParty Party)
    {
        public bool Matches(DraftObservation other) =>
            Order.Lines.SequenceEqual(other.Order.Lines) &&
            this == other with { Order = other.Order with { Lines = Order.Lines } };
    }

    public async Task<DraftObservation> DraftParty(Guid tenant, Guid company, Guid customer, Guid order,
        DraftRuleKey key, CancellationToken ct)
    {
        var accepted = await conversions.Prepare(tenant, company, key.QuoteId, key.QuoteRevision, ct);
        if (accepted.Order is not { FromQuote: true } linked || linked.Id != order ||
            linked.CustomerId != customer || linked.CompanyId != company || accepted.Terms.CustomerId != customer ||
            accepted.Terms.CompanyId != company || accepted.Terms.QuoteId != key.QuoteId ||
            accepted.Terms.Revision != key.QuoteRevision || accepted.Terms.Currency != "EUR") throw Conflict();

        var (current, party) = await Load(tenant, company, customer, order, ct);
        if (current.ContractId != key.ContractId || current.Edition != key.Edition ||
            party.CustomerId != customer || party.RecipientId != key.RecipientId) throw Conflict();
        var proof = accepted.Terms;
        return new(linked, proof.AcceptanceId, proof.ReleaseId, proof.VariantId, proof.AcceptedAt, proof.Digest,
            current, party);
    }

    public async Task<(BillableOrder Order, BillParty Party)> Load(Guid tenant, Guid company, Guid customer,
        Guid order, CancellationToken ct)
    {
        var record = await orders.Contract(tenant, customer, order, ct);
        var entry = record.Order;
        if (entry.CompanyId != company || entry.CustomerId != customer || entry.Id != order) throw Missing();
        var edition = record.Versions.LastOrDefault() ?? throw Conflict();
        if (edition.Work.Currency != "EUR") throw Invalid();
        var lines = edition.Work.Lines.Select(row => new InvoiceLine(InvoiceRules.Text(row.Name, 160),
            row.Quantity, row.Unit, InvoiceRules.UnitCode(row.Unit), row.Net)).ToArray();
        if (lines.Length is 0 or > 200 ||
            lines.Any(row => InvoiceRules.Value(row.Quantity) <= 0m || InvoiceRules.Value(row.Net) <= 0m) ||
            lines.Sum(row => InvoiceRules.Value(row.Net)) != InvoiceRules.Value(edition.Work.Net)) throw Invalid();
        var billable = new BillableOrder(customer, order, company, entry.Number, entry.Title, edition.Id,
            edition.Number, edition.Work.Delivery, lines, edition.Work.Net);
        return (billable, await Party(tenant, customer, ct));
    }
}
