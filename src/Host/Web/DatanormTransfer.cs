using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Api;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Integrations;
using Microsoft.AspNetCore.DataProtection;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Host;

internal sealed partial class TransferService
{
    public Task<DatanormReport> PreviewPrices(Guid tenantId, string profile, DatanormInput input, CancellationToken ct) =>
        Prices(tenantId, profile, input, null, ct);

    public Task<DatanormReport> CommitPrices(Guid tenantId, string profile, ConfirmDatanorm input, CancellationToken ct) =>
        input.Confirmed && input.File is not null && input.Ticket is { Length: > 0 and <= 4096 }
            ? Prices(tenantId, profile, input.File, input.Ticket, ct) : throw Invalid();

    private static string Digest<T>(T value) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private async Task<DatanormReport> Prices(Guid tenantId, string profile, DatanormInput input,
        string? ticket, CancellationToken ct)
    {
        var actor = await Owner(tenantId, ct);
        if (input.Content is not { Length: > 0 and <= DatanormFile.MaxBytes } data ||
            input.ManufacturerId == Guid.Empty || input.GroupId == Guid.Empty || input.SupplierId == Guid.Empty ||
            input.ValidFrom.Year is < 1900 or > 9998 || input.ListDiscount?.Length > 6 ||
            input.Rates is { Length: > DatanormFile.MaxArticles } ||
            profile != "datanorm" && (input.ListDiscount != null || input.Rates is { Length: > 0 })) throw Invalid();
        var digest = Digest(new { profile, input });
        var protector = protection.CreateProtector("CraftOS.Datanorm.v1", tenantId.ToString(), actor.UserId.ToString(),
            actor.MembershipId.ToString(), digest).ToTimeLimitedDataProtector();
        string? expected = null;
        if (ticket is not null)
        {
            try { expected = protector.Unprotect(ticket); }
            catch (CryptographicException) { throw Conflict(); }
        }

        var source = SupplierCatalog.Read(profile, data);
        var file = source.Sheet;
        if (file.Issues.Length > 0)
        {
            if (ticket != null) throw Conflict();
            return new(file.Version, file.Issued, file.Currency, file.Supplementary, [], null,
                file.Issues.Select(e => new TransferIssue(e.Line, e.Code)).ToArray(), null, false, source.Format);
        }
        var groups = file.Articles.Where(a => a.ListPrice).GroupBy(a => a.DiscountGroup)
            .Select(g => new DatanormGroup(g.Key, g.Count())).OrderBy(g => g.Code, StringComparer.Ordinal).ToArray();
        var codes = groups.Select(g => g.Code).ToHashSet(StringComparer.Ordinal);
        var discounts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var rate in input.Rates ?? [])
        {
            if (rate?.Group == null || rate.Discount is not { Length: > 0 and <= 6 } ||
                !codes.Contains(rate.Group) || !discounts.TryAdd(rate.Group, rate.Discount)) throw Invalid();
        }
        var articles = file.Articles.Select(a => new FeedArticle(a.Line, a.Number, a.MakerNumber, a.Name, a.Unit,
            a.Quantity, a.Amount, a.ListPrice, a.DiscountGroup,
            a.ListPrice ? discounts.GetValueOrDefault(a.DiscountGroup) ?? input.ListDiscount : null)).ToArray();
        var feed = new SupplierFeed(input.SupplierId, input.ManufacturerId, input.GroupId,
            source.Effective ?? input.ValidFrom, file.Currency!, source.Format, digest, articles,
            StrictIdentity: profile != "datanorm", ExpectedSupplier: source.Partner);

        async Task<FeedPartner> Supplier()
        {
            var master = await suppliers.Read(tenantId, input.SupplierId, ct);
            var current = master.Versions[0];
            if (current.Details.Active != true) throw Conflict();
            return new(master.Id, master.Number, current.Details.Name!, current.Revision);
        }

        bool Approve(FeedReview preview)
        {
            if (expected == null) return false;
            if (expected != Digest(preview)) throw Conflict();
            return true;
        }

        var report = await catalog.ImportSupply(tenantId, feed, Supplier, Approve, ct);
        var changes = report.Issues.Length == 0 && report.Items.Any(r => r.State != "same");
        if (ticket != null && !changes) throw Conflict();
        var proof = ticket == null && changes ? protector.Protect(Digest(report), TimeSpan.FromMinutes(10)) : null;
        return new(file.Version, file.Issued, file.Currency, file.Supplementary, groups, report,
            report.Issues.Select(e => new TransferIssue(e.Line, e.Code)).ToArray(), proof, ticket != null,
            source.Format, source.Origin, source.Reference, source.Effective);
    }
}
