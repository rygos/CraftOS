using CraftOS.Billing.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Host;

internal sealed class InvoiceMatching(IBilling invoices, IPurchaseMatches purchases, IProjectWork projects)
    : IInvoiceMatching
{
    public async Task<Guid[]?> Matched(Guid tenant, Guid company, Guid[] ids, CancellationToken ct)
    {
        if (!await purchases.Accessible(tenant, company, ct)) return null;
        return ids.Length == 0 ? [] : await purchases.Matched(tenant, company, ids, ct);
    }

    private async Task<PurchaseBill> Source(Guid tenant, Guid company, Guid incoming, CancellationToken ct)
    {
        if (!await purchases.Accessible(tenant, company, ct)) throw Forbidden();
        var original = await invoices.Incoming(tenant, company, incoming, ct);
        if (original.Transfer is not { } link || original.Inspection.Status != "checked" ||
            original.Inspection.Invoice is not { } bill || link.Digest != original.Digest ||
            link.IncomingId != incoming || link.OrderReference != bill.OrderReference ||
            link.Number != bill.Number || link.Seller != bill.Seller.Name) throw Missing();
        var address = bill.Seller.Address;
        return new(incoming, original.Digest, link.OrderReference, bill.Seller.Name,
            new(address.Street, address.PostalCode, address.City, address.Country), bill.Number, bill.IssuedOn, bill.Net,
            bill.Type == "380" && !bill.Planned && bill.Previous.Length == 0,
            bill.Lines.Select(l => new BilledItem(l.Id, l.Name, l.Quantity, l.Unit, l.Basis, l.Price, l.Net)).ToArray());
    }

    public async Task<InvoiceComparison> Inspect(Guid tenant, Guid company, Guid incoming, CancellationToken ct)
    {
        var bill = await Source(tenant, company, incoming, ct);
        return await Accounts(tenant, company, await purchases.Compare(tenant, company, bill, ct), ct);
    }

    private async Task<InvoiceComparison> Accounts(Guid tenant, Guid company, InvoiceComparison match, CancellationToken ct)
    {
        var lines = match.Lines.ToArray();
        var writable = match.CanConfirm;
        var files = new Dictionary<Guid, ProjectFile>();
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (line.Account is not { } account) continue;
            var project = account.Project;
            if (!files.TryGetValue(project.ProjectId, out var file))
            {
                file = await projects.ReadFile(tenant, project.CustomerId, project.ProjectId, null, ct);
                if (file.Partial || file.Project.CompanyId != company || !file.Rights.Costs || !file.Rights.Orders)
                    throw Forbidden();
                files.Add(project.ProjectId, file);
            }
            var value = file.Values.SingleOrDefault(v => v.Purchase is { } source &&
                source.IncomingId == match.IncomingId && source.Position == line.Position);
            if (value != null)
            {
                if (match.MatchedAt == null || value.PackageId != account.Target?.PackageId) throw Conflict();
                lines[index] = line with { Account = account with { Recorded = true, Approved = value.ApprovedAt != null } };
                continue;
            }
            writable &= file.Rights.Values;
            var choices = file.Packages.Where(p => p.OrderId.HasValue)
                .Select(p => new CostOption(p.Id, p.Title, p.OrderId!.Value,
                    file.Orders.Single(o => o.Id == p.OrderId).Number)).ToArray();
            var target = account.Target;
            var problem = file.Closed ? "closed" : choices.Length == 0 ? "package" : null;
            if (account.Plan is { } plan)
            {
                var original = file.Values.SingleOrDefault(v => v.Id == plan.Id && v.Stage == "plan" &&
                    v.Metric == "material" && v.Material == plan.Name && v.Amount == plan.Quantity &&
                    v.Unit == plan.Unit && v.Source == plan.Source);
                if (original == null || target != null && target.PackageId != original.PackageId) problem = "plan";
                else target ??= choices.SingleOrDefault(c => c.PackageId == original.PackageId);
                if (target == null) problem ??= "package";
            }
            lines[index] = line with { Problem = line.Problem ?? problem,
                Account = account with { Target = target, Options = target == null ? choices : null } };
        }
        var pending = match.MatchedAt == null || lines.Any(l => l.Account is { Recorded: false });
        return match with { Lines = lines, CanConfirm = pending && writable && match.Problem == null &&
            lines.All(l => l.Problem == null) };
    }

    public async Task<InvoiceComparison> Confirm(Guid tenant, Guid company, Guid incoming, ConfirmMatch request,
        CancellationToken ct)
    {
        if (!request.Confirmed || request.OrderId == Guid.Empty || request.Revision < 1 ||
            request.Accounts is not { Length: <= 100 } choices || choices.Any(c => c == null || c.PackageId == Guid.Empty) ||
            choices.DistinctBy(c => c.Position).Count() != choices.Length) throw Invalid();
        var bill = await Source(tenant, company, incoming, ct);
        var current = await purchases.Compare(tenant, company, bill, ct);
        if (!current.CanConfirm) throw Forbidden();
        var review = await Accounts(tenant, company, current, ct);
        if (request.Digest != bill.Digest || review.OrderId != request.OrderId || review.Revision != request.Revision ||
            review.ReceiptKey == null || request.ReceiptKey != review.ReceiptKey ||
            review.Problem != null || review.Lines.Any(l => l.Problem != null) ||
            choices.Length != review.Lines.Count(l => l.Account != null)) throw Conflict();

        for (var index = 0; index < review.Lines.Length; index++)
        {
            var line = review.Lines[index];
            if (line.Account is not { } account) continue;
            var choice = choices.SingleOrDefault(c => c.Position == line.Position) ?? throw Invalid();
            var target = account.Target ?? account.Options?.SingleOrDefault(c => c.PackageId == choice.PackageId);
            if (target == null || target.PackageId != choice.PackageId) throw Conflict();
            review.Lines[index] = line with { Account = account with { Target = target, Options = null } };
        }
        if (!review.CanConfirm)
        {
            if (review.MatchedAt != null && review.Lines.All(l => l.Account == null || l.Account.Recorded)) return review;
            throw Forbidden();
        }

        var saved = await purchases.Record(tenant, company, bill, review, ct);
        var pending = await Accounts(tenant, company, saved, ct);
        foreach (var group in pending.Lines.Where(l => l.Account is { Recorded: false }).GroupBy(l => l.Account!.Project))
        {
            var costs = group.Select(line => Cost(saved, line)).ToArray();
            await projects.RecordCosts(tenant, company, group.Key.CustomerId, group.Key.ProjectId, costs, ct);
        }
        return await Accounts(tenant, company, saved, ct);
    }

    private static PurchasedCost Cost(InvoiceComparison match, LineComparison line)
    {
        var account = line.Account!;
        var target = account.Target!;
        var source = new PurchaseSource(match.IncomingId, match.Invoice, line.Bill.Id, match.OrderNumber,
            line.Position!.Value, target.OrderId, target.OrderNumber,
            line.Deliveries!.Select(l => $"{l.Slip}/{l.SlipLine} · {l.Quantity} {line.Unit}").ToArray());
        var plan = account.Plan;
        return new(target.PackageId, line.Bill.Net, source, plan?.Id, plan?.Name, plan?.Unit, plan?.Quantity, plan?.Source);
    }
}
