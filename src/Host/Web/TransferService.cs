using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Api;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Integrations;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.AspNetCore.DataProtection;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Host;

internal sealed partial class TransferService(ITenantGate gate, ICustomerTransfers clients, ICatalogTransfers catalog,
    ISuppliers suppliers, IDataProtectionProvider protection) : ITransfers
{
    private static string[] Headers(string profile) => profile switch
    {
        "customers" => ["Kundenbezug", "Nummer", "Art", "Name", "Kontaktbezug", "Kontakt", "E-Mail", "Telefon"],
        "tooltime" => ["Kundennummer", "Firma", "Vorname", "Nachname", "E-Mail", "Telefon"],
        "catalog" => ["Nummer", "Name", "Hersteller", "Herstellername", "Herstellerartikel", "Gruppe", "Gruppenname"],
        _ => throw Invalid()
    };

    private static ClientRecord Client(string profile, string[] fields, int line)
    {
        if (profile == "customers")
            return new(line, fields[0], fields[1], fields[2], fields[3], fields[4], fields[5], fields[6], fields[7]);
        var number = fields[0].Trim().ToUpperInvariant();
        var company = fields[1].Trim();
        var contact = string.Join(' ', fields[2..4].Select(s => s.Trim()).Where(s => s.Length > 0));
        var business = company.Length > 0;
        var hasContact = contact.Length + fields[4].Length + fields[5].Length > 0;
        return new(line, number, number, business ? "business" : "private", business ? company : contact,
            hasContact ? number : "", hasContact && contact.Length == 0 ? company : contact, fields[4], fields[5]);
    }

    private Task<ModuleActor> Owner(Guid tenantId, CancellationToken ct) =>
        gate.WithActor(tenantId, actor => Task.FromResult(actor.Owner && actor.TenantId == tenantId
            ? actor : throw Forbidden()), ct);

    public Task<TransferReport> Preview(Guid tenantId, TransferFile file, CancellationToken ct) =>
        Process(tenantId, file, null, ct);

    public Task<TransferReport> Commit(Guid tenantId, ConfirmTransfer input, CancellationToken ct) =>
        input.Confirmed && input.File is not null && input.Ticket is { Length: > 0 and <= 4096 }
            ? Process(tenantId, input.File, input.Ticket, ct) : throw Invalid();

    private async Task<TransferReport> Process(Guid tenantId, TransferFile file, string? ticket, CancellationToken ct)
    {
        var actor = await Owner(tenantId, ct);
        if (file.Content is not { Length: > 0 and <= TabularFile.MaxBytes } data ||
            file.Profile is not ("customers" or "catalog" or "tooltime") ||
            file.Format is not ("csv" or "json" or "xlsx")) throw Invalid();
        var protector = protection.CreateProtector("CraftOS.Transfer.v1", tenantId.ToString(), actor.UserId.ToString(),
            actor.MembershipId.ToString(), file.Profile, file.Format, Convert.ToHexString(SHA256.HashData(data)))
            .ToTimeLimitedDataProtector();
        string? expected = null;
        if (ticket is not null)
        {
            try { expected = protector.Unprotect(ticket); }
            catch (CryptographicException) { throw Conflict(); }
        }
        string[][] rows;
        try { rows = TabularFile.Read(file.Format, Headers(file.Profile), data); }
        catch (TableException e)
        {
            if (ticket is not null) throw Conflict();
            return new(new(0, 0, 0), [new(e.Row, "format")], null, false);
        }
        // Preserve the established catalog and unconfigured CRM ticket payload; a configured CRM
        // import must also bind the exact current edition and previously approved next floor.
        static string Proof(TransferCounts counts, ClientNumberContinuation? continuation) => continuation is null
            ? JsonSerializer.Serialize(counts) : JsonSerializer.Serialize(new { Counts = counts, NumberContinuation = continuation });
        bool Approve(TransferCounts counts, ClientNumberContinuation? continuation = null)
        {
            if (expected is null) return false;
            if (Proof(counts, continuation) != expected) throw Conflict();
            return true;
        }

        TransferCounts totals;
        TransferIssue[] issues;
        ClientNumberContinuation? numberContinuation = null;
        if (file.Profile == "catalog")
        {
            var articles = rows.Select((v, i) => new ArticleRecord(i + 2, v[0], v[1], v[2], v[3], v[4], v[5], v[6])).ToArray();
            TransferCounts Count(ArticleImport a) => new(rows.Length, a.Created, a.Matched,
                Manufacturers: a.Manufacturers, Groups: a.Groups);
            var result = await catalog.ImportArticles(tenantId, articles, a => Approve(Count(a)), ct);
            totals = Count(result);
            issues = result.Issues.Select(i => new TransferIssue(i.Line, i.Code)).ToArray();
        }
        else
        {
            var records = rows.Select((v, i) => Client(file.Profile, v, i + 2)).ToArray();
            TransferCounts Count(ClientImport c) => new(rows.Length, c.Created, c.Matched, c.NewPeople,
                c.KnownPeople, c.Links, c.ExistingLinks);
            var result = await clients.ImportClients(tenantId, file.Profile == "tooltime" ? "tooltime" : "craftos",
                records, c => Approve(Count(c), c.NumberContinuation), ct);
            totals = Count(result);
            numberContinuation = result.NumberContinuation;
            issues = result.Issues.Select(i => new TransferIssue(i.Line, i.Code)).ToArray();
        }
        if (issues.Length > 0 && ticket is not null) throw Conflict();
        var proof = ticket is null && issues.Length == 0
            ? protector.Protect(Proof(totals, numberContinuation), TimeSpan.FromMinutes(10)) : null;
        return new(totals, issues, proof, ticket is not null, numberContinuation);
    }

    public async Task<ExportedFile> Export(Guid tenantId, RequestExport input, CancellationToken ct)
    {
        await Owner(tenantId, ct);
        if (input.Profile is not ("customers" or "catalog") || input.After == Guid.Empty) throw Invalid();
        var mime = input.Format switch
        {
            "csv" => "text/csv; charset=utf-8",
            "json" => "application/json",
            "xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            _ => throw Invalid()
        };
        Guid? next;
        string[][] rows;
        if (input.Profile == "customers")
        {
            var page = await clients.ExportClients(tenantId, input.After, ct);
            rows = page.Records.Select(c => new[] { c.Reference, c.Number, c.Kind, c.Name,
                c.ContactReference, c.Contact, c.Email, c.Phone }).ToArray();
            next = page.Next;
        }
        else
        {
            var page = await catalog.ExportArticles(tenantId, input.After, ct);
            rows = page.Records.Select(a => new[] { a.Number, a.Name, a.Manufacturer, a.ManufacturerName,
                a.MakerNumber, a.Group, a.GroupName }).ToArray();
            next = page.Next;
        }
        try
        {
            var bytes = TabularFile.Write(input.Format, Headers(input.Profile), rows);
            return new(bytes, mime, $"craftos-{input.Profile}.{input.Format}", next);
        }
        catch (TableException) { throw Conflict(); }
    }
}
