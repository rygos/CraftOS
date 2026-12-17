using System.Text.Json.Serialization;

namespace CraftOS.Sales.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GaebSource(Guid CompanyId, byte[]? File);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ImportGaeb(Guid CompanyId, Guid RequestId, byte[]? File, string? Digest);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GaebChange(string? Id, string? Quantity, string? Unit);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviseGaeb(Guid CompanyId, Guid RequestId, long Revision, string? Reason, GaebChange[]? Changes);

public sealed record GaebProject(string? Code, string? Title, string Currency, string? CurrencyName);
public sealed record GaebLevel(string Type, string? Label, int Length, bool Numeric, string? Alignment);
public sealed record GaebLine(string Id, string Part, string? Index, string Number, int Depth, string? Label,
    string? Detail, string? Quantity, string? Unit);
public sealed record GaebDocument(string Version, int Phase, string Date, GaebProject? Project, string Id, string Name,
    string Title, string? Issued, string TextMode, GaebLevel[] Levels, GaebLine[] Lines);
public sealed record GaebInspection(string? Issue, string? Digest, GaebDocument? Document);
public sealed record GaebDraft(Guid Id, long Revision, string SourceDigest, GaebDocument Document,
    string? Reason, Guid ActorId, DateTime OccurredAt);
public sealed record GaebEntry(Guid Id, long Revision, string Title, int Phase, string Version,
    int Positions, DateTime OccurredAt);
public sealed record GaebPage(bool Import, bool Export, GaebEntry[] Items, Guid? Next);

public interface IGaebDrafts
{
    Task<GaebPage> List(Guid tenantId, Guid companyId, Guid? after, CancellationToken ct);
    Task<GaebDraft> Read(Guid tenantId, Guid companyId, Guid id, long revision, CancellationToken ct);
    Task<GaebInspection> Inspect(Guid tenantId, GaebSource source, CancellationToken ct);
    Task<GaebDraft> Import(Guid tenantId, ImportGaeb input, CancellationToken ct);
    Task<GaebDraft> Revise(Guid tenantId, Guid id, ReviseGaeb input, CancellationToken ct);
    Task<byte[]> Export(Guid tenantId, Guid companyId, Guid id, long revision, int phase, CancellationToken ct);
}
