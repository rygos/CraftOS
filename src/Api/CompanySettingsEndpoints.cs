using System.Text.Json.Serialization;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModuleInput(long Revision, [property: JsonRequired] bool Enabled);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LetterheadInput(long Revision, string? Lines);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SeriesInput(long Revision, string? Prefix, long Next, Guid LetterheadId, string? Profile,
    NumberingInput? Numbering);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NumberingInput(string? Mode, string? Separator, int Digits, long ConfirmedNext, string? Reason)
{
    internal NumberingChange Change() => new(Mode, Separator, Digits, ConfirmedNext, Reason);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DocumentInput(long Edition, Guid RequestId, DateOnly Date, string? Title, long NetCents, string? ManualNumber);

public static class CompanySettingsEndpoints
{
    public static void MapCompanySettings(this IEndpointRouteBuilder endpoints)
    {
        var settings = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/organization/companies/{companyId:guid}/configuration")
            .WithTags("Tenancy").WithMetadata(new AccountAccess());
        settings.MapGet("", (Guid tenantId, Guid companyId, ICompanySettings service, CancellationToken ct) =>
            service.ReadSetup(tenantId, companyId, ct));
        settings.MapPut("/modules/{module}", (Guid tenantId, Guid companyId, string module, ModuleInput body,
            ICompanySettings service, CancellationToken ct) =>
            service.SetModule(tenantId, companyId, body.Revision, module, body.Enabled, ct));
        settings.MapPost("/letterheads", (Guid tenantId, Guid companyId, LetterheadInput body,
            ICompanySettings service, CancellationToken ct) =>
            service.AddLetterhead(tenantId, companyId, body.Revision, body.Lines, ct));
        settings.MapPost("/series", (Guid tenantId, Guid companyId, SeriesInput body,
            ICompanySettings service, CancellationToken ct) =>
            service.SaveSeries(tenantId, companyId, body.Revision, null, body.Prefix, body.Next, body.LetterheadId,
                body.Profile, body.Numbering?.Change(), ct));
        settings.MapPut("/series/{seriesId:guid}", (Guid tenantId, Guid companyId, Guid seriesId, SeriesInput body,
            ICompanySettings service, CancellationToken ct) =>
            service.SaveSeries(tenantId, companyId, body.Revision, seriesId, body.Prefix, body.Next, body.LetterheadId,
                body.Profile, body.Numbering?.Change(), ct));
        settings.MapPost("/series/{seriesId:guid}/documents", (Guid tenantId, Guid companyId, Guid seriesId,
            DocumentInput body, ICompanySettings service, CancellationToken ct) =>
            service.IssueDocument(tenantId, companyId, seriesId, body.Edition, body.RequestId, body.Date, body.Title, body.NetCents,
                body.ManualNumber, ct));
        settings.MapGet("/series/{seriesId:guid}/documents", (Guid tenantId, Guid companyId, Guid seriesId,
            long? before, ICompanySettings service, CancellationToken ct) =>
            service.Documents(tenantId, companyId, seriesId, before, ct));
        settings.MapGet("/archive/{documentId:guid}", (Guid tenantId, Guid companyId, Guid documentId,
            ICompanySettings service, CancellationToken ct) =>
            service.ArchiveCopy(tenantId, companyId, documentId, ct));
    }
}
