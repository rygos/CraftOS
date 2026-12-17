using CraftOS.Catalog.Contracts.V1;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Documents.Contracts.V1;
using CraftOS.Sales.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Sales.CostMath;
using static CraftOS.Sales.QuoteRules;

namespace CraftOS.Sales;

public sealed class QuoteComposer(IForms forms, IFormSources companies, ICustomers customers,
    IAssemblies assemblies, ICalculations calculations)
{
    public async Task<QuoteView> Authorized(Guid tenant, QuoteView quote, CancellationToken ct)
    {
        await forms.CheckQuoteEdition(tenant, quote.CompanyId, quote.German.FormId, quote.German.Edition, ct);
        if (quote.English is { } second)
            await forms.CheckQuoteEdition(tenant, quote.CompanyId, second.FormId, second.Edition, ct);
        return quote;
    }

    public async Task CheckCustomer(Guid tenant, QuoteCustomer quoteCustomer, CancellationToken ct)
    {
        var customer = (await customers.Read(tenant, quoteCustomer.Id, ct)).Customer;
        if (customer.Archived || customer.Revision != quoteCustomer.Revision) throw Conflict();
    }

    public async Task<QuoteAvailability> Availability(Guid tenant, Guid companyId, CancellationToken ct)
    {
        if (companyId == Guid.Empty) throw Invalid();
        var company = await companies.Company(tenant, companyId, null, ct);
        if (company.Id != companyId) throw Forbidden();
        return new(company.Enabled);
    }

    public async Task CheckCompany(Guid tenant, Guid companyId, CancellationToken ct, bool allowSuspended = false)
    {
        var availability = await Availability(tenant, companyId, ct);
        if (!allowSuspended && !availability.Enabled) throw Forbidden();
    }

    private async Task<QuoteCustomer> Customer(Guid tenant, NewQuote input, CancellationToken ct)
    {
        var customer = (await customers.Read(tenant, input.CustomerId, ct)).Customer;
        var book = await customers.Addresses(tenant, customer.Id, ct);
        if (customer.Archived || customer.Revision != input.CustomerRevision || book.Revision != customer.Revision)
            throw Conflict();
        var addresses = book.Addresses.Where(a => a.Selected)
            .Select(a => new QuoteAddress(a.Id, a.Kind, a.Street, a.PostalCode, a.City, a.Country)).ToArray();
        return new(customer.Id, customer.Revision, customer.Number, customer.Name, addresses);
    }

    private async Task<QuoteLayout> Layout(Guid tenant, Guid companyId, DateOnly issued, QuoteCustomer customer,
        QuoteLetter letter,
        bool english, CancellationToken ct)
    {
        if (letter.FormId == Guid.Empty || letter.Edition < 1) throw Invalid();
        var billing = customer.Addresses.FirstOrDefault(a => a.Kind == "billing");
        var recipient = billing is null ? customer.Name :
            $"{customer.Name}\n{billing.Street}\n{billing.PostalCode} {billing.City}\n{billing.Country}";
        var parameters = new PrintForm(letter.Edition, recipient, Label(letter.Title, 140), issued, letter.Message);
        var page = await forms.PrepareQuote(tenant, companyId, letter.FormId, parameters, english, ct);
        return new(letter.FormId, letter.Edition, page.Brand, page.Color, page.Logo, page.Company,
            page.Header, page.Recipient, page.Subject, page.Content);
    }

    private async Task<QuoteItem> Item(Guid tenant, QuoteItemInput line, string currency, CancellationToken ct)
    {
        if (line.EstimateId is Guid estimateId)
        {
            if (estimateId == Guid.Empty || line.Assembly != null || line.Quantity != null ||
                line.UnitNet != null || line.Unit != null || line.Name != null) throw Invalid();
            var estimate = await calculations.Estimate(tenant, estimateId, ct);
            if (estimate.Currency != currency) throw Conflict();
            return Line(line, estimate.Title, "PAU", 1, Positive(estimate.Net, 2, 1000000000000m), null);
        }
        var quantity = Positive(line.Quantity, 6);
        var price = Positive(line.UnitNet);
        if (line.Assembly is not { } link)
            return Line(line, Label(line.Name, 160), Label(line.Unit, 16), quantity, price, null);
        if (link.AssemblyId == Guid.Empty || link.EditionId == Guid.Empty || line.Unit != null || line.Name != null)
            throw Invalid();
        var expanded = await assemblies.Resolve(tenant, link.AssemblyId, new(link.EditionId, line.Quantity), ct);
        var root = expanded.Root;
        if (root.Id != link.AssemblyId || root.EditionId != link.EditionId || expanded.Materials.Any(m => m.Variant.Retired))
            throw Conflict();
        var components = expanded.Materials.Select(m =>
            new ComponentReference(m.Variant.Id, m.ProductName + " · " + m.Variant.Code, m.Quantity, m.Unit))
            .Concat(expanded.Services.Select(s => new ComponentReference(s.Service.Id, s.Service.Name,
                s.Quantity, s.Service.Unit))).ToArray();
        return Line(line, root.Name, root.Unit, quantity, price,
            new(root.Id, root.EditionId, root.Revision, root.Number, root.Kind, components));
    }

    public async Task<QuoteView> Revise(Guid tenant, Guid actor, QuoteView source, ReviseQuote input, CancellationToken ct)
    {
        await Authorized(tenant, source, ct);
        if (input.Letters is not { } letters)
            return QuoteRevisions.Apply(source, input, actor, DateTime.UtcNow);
        if (letters.German is null || letters.German.FormId == letters.English?.FormId ||
            (source.English is null) != (letters.English is null)) throw Invalid();
        Task<QuoteLayout> Resolve(QuoteLetter letter, bool english) =>
            Layout(tenant, input.CompanyId, letters.Issued, source.Customer, letter, english, ct);

        var german = await Resolve(letters.German, false);
        var english = letters.English is null ? null : await Resolve(letters.English, true);
        if (german != await Resolve(letters.German, false) ||
            letters.English != null && english != await Resolve(letters.English, true)) throw Conflict();
        return QuoteRevisions.Apply(source, input, actor, DateTime.UtcNow, german, english);
    }

    public async Task<QuoteView> Compose(Guid tenant, Guid actor, NewQuote input, CancellationToken ct)
    {
        Validate(input);
        var customer = await Customer(tenant, input, ct);
        var german = await Layout(tenant, input.CompanyId, input.Issued, customer, input.German!, false, ct);
        var english = input.English is null ? null : await Layout(tenant, input.CompanyId, input.Issued, customer, input.English, true, ct);
        var variants = new List<QuoteVariant>();
        foreach (var variant in input.Variants!)
        {
            var items = new List<QuoteItem>();
            foreach (var line in variant.Items!) items.Add(await Item(tenant, line, input.Currency!, ct));
            variants.Add(Variant(variant.Name, variant.EnglishName, items.ToArray()));
        }
        // Do not mix a newly published header, text or customer edit with the captured line items.
        if (german != await Layout(tenant, input.CompanyId, input.Issued, customer, input.German!, false, ct) ||
            input.English != null && english != await Layout(tenant, input.CompanyId, input.Issued, customer, input.English, true, ct) ||
            (await customers.Read(tenant, input.CustomerId, ct)).Customer.Revision != customer.Revision)
            throw Conflict();
        return new(Guid.CreateVersion7(), 1, input.CompanyId, customer, input.Issued, input.ValidUntil, input.Currency!,
            german, english, variants.ToArray(), actor, DateTime.UtcNow);
    }
}
