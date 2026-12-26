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
    // The existing API contract dispatches catalog files here. Other profiles continue to use
    // the shared transfer implementation, including its customer-specific confirmation proof.
    Task<TransferReport> ITransfers.Preview(Guid tenantId, TransferFile file, CancellationToken ct) =>
        file.Profile == "catalog" ? ArticleFile(tenantId, file, null, ct) : Preview(tenantId, file, ct);

    Task<TransferReport> ITransfers.Commit(Guid tenantId, ConfirmTransfer input, CancellationToken ct)
    {
        if (input.File?.Profile != "catalog") return Commit(tenantId, input, ct);
        if (!input.Confirmed || input.Ticket is not { Length: > 0 and <= 4096 }) throw Invalid();
        return ArticleFile(tenantId, input.File, input.Ticket, ct);
    }

    private async Task<TransferReport> ArticleFile(Guid tenantId, TransferFile file, string? ticket, CancellationToken ct)
    {
        var actor = await Owner(tenantId, ct);
        if (file.Content is not { Length: > 0 and <= TabularFile.MaxBytes } data ||
            file.Format is not ("csv" or "json" or "xlsx")) throw Invalid();
        var protector = protection.CreateProtector("CraftOS.Transfer.v1", tenantId.ToString(), actor.UserId.ToString(),
            actor.MembershipId.ToString(), "catalog", file.Format, Convert.ToHexString(SHA256.HashData(data)))
            .ToTimeLimitedDataProtector();
        string? expected = null;
        if (ticket != null)
        {
            try { expected = protector.Unprotect(ticket); }
            catch (CryptographicException) { throw Conflict(); }
        }
        string[][] rows;
        try { rows = TabularFile.Read(file.Format, Headers("catalog"), data); }
        catch (TableException e)
        {
            if (ticket != null) throw Conflict();
            return new(new(0, 0, 0), [new(e.Row, "format")], null, false);
        }

        TransferCounts Counts(ArticleImport plan) => new(rows.Length, plan.Created, plan.Matched,
            Manufacturers: plan.Manufacturers, Groups: plan.Groups);
        // Keep the existing proof for tenants without configured series. Even an identical
        // proposed floor needs fresh confirmation if the edition or the current floor changed.
        string Proof(ArticleImport plan) => plan.NumberContinuations is null
            ? JsonSerializer.Serialize(Counts(plan))
            : JsonSerializer.Serialize(new { Counts = Counts(plan), plan.NumberContinuations });
        bool Approve(ArticleImport plan)
        {
            if (expected is null) return false;
            if (expected != Proof(plan)) throw Conflict();
            return true;
        }

        var articles = rows.Select((v, i) => new ArticleRecord(i + 2, v[0], v[1], v[2], v[3], v[4], v[5], v[6])).ToArray();
        var result = await catalog.ImportWithSeries(tenantId, articles, Approve, ct);
        var issues = result.Issues.Select(i => new TransferIssue(i.Line, i.Code)).ToArray();
        if (issues.Length > 0 && ticket != null) throw Conflict();
        var proof = ticket is null && issues.Length == 0 ? protector.Protect(Proof(result), TimeSpan.FromMinutes(10)) : null;
        return new(Counts(result), issues, proof, ticket != null, CatalogContinuations: result.NumberContinuations);
    }
}
