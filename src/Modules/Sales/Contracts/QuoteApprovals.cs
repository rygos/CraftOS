using System.Text.Json.Serialization;

namespace CraftOS.Sales.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReleaseQuote(Guid CompanyId, long Revision, Guid CustomerId, Guid UserId, string? Language,
    string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WithdrawQuote(Guid CompanyId, long Revision, Guid ReleaseId, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InkPoint([property: JsonRequired] int X, [property: JsonRequired] int Y);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AcceptQuote(Guid QuoteId, long Revision, Guid VariantId, string? Digest, string? Currency,
    string? Net, [property: JsonRequired] bool Confirmed, string? SignedName, InkPoint[][]? Ink);

public sealed record ReleaseDetails(Guid Id, Guid UserId, string Language, Guid ActorId, DateTime OccurredAt,
    string Reason, Guid? WithdrawnBy, DateTime? WithdrawnAt, string? WithdrawalReason);

public sealed record ApprovalState(Guid TenantId, string State, long Current, bool CanRelease, bool CanWithdraw, bool CanReadProof,
    ReleaseDetails? Release, long? AcceptedRevision, bool CanReadOrder);

public sealed record PublishedVariant(Guid Id, string Name, string Net, string Declaration,
    QuotePrintLine[] Items, PackagePrice[] Packages);
public sealed record PublishedQuote(Guid Id, long Revision, string Language, string Currency, DateOnly Issued,
    DateOnly ValidUntil, string Title, string Company, string Header, string Brand, string Color, string? Logo,
    string Recipient, string Introduction, PublishedVariant[] Variants);
public sealed record PortalQuoteRow(Guid ReleaseId, string Title, string Company, long Revision, DateOnly ValidUntil,
    bool Accepted);
public sealed record PortalQuotePage(PortalQuoteRow[] Items, Guid? Next);
public sealed record PortalQuote(Guid ReleaseId, string Digest, PublishedQuote Offer, bool Accepted);
public sealed record SignedAcceptance(Guid Id, Guid TenantId, Guid CompanyId, Guid CustomerId, Guid ReleaseId,
    Guid QuoteId, long Revision, Guid UserId, string Digest, string Language, Guid VariantId, string Variant,
    Guid[] Selected, string Currency, string Net, string Declaration, DateTime AcceptedAt, string SignedName,
    InkPoint[][]? Ink);
public sealed record AcceptanceProof(PublishedQuote Offer, SignedAcceptance Acceptance);

public interface IQuotePrinter
{
    byte[] Create(QuotePrint document);
    byte[] Create(AcceptanceProof proof);
}

public interface IQuoteApprovals
{
    Task<ApprovalState> Status(Guid tenantId, Guid companyId, Guid id, long revision, CancellationToken ct);
    Task<ApprovalState> Release(Guid tenantId, Guid id, ReleaseQuote input, CancellationToken ct);
    Task<ApprovalState> Withdraw(Guid tenantId, Guid id, WithdrawQuote input, CancellationToken ct);
    Task<AcceptanceProof> Evidence(Guid tenantId, Guid companyId, Guid id, long revision, CancellationToken ct);
}

public interface IPortalQuotes
{
    Task<PortalQuotePage> List(Guid tenantId, Guid? after, CancellationToken ct);
    Task<PortalQuote> Read(Guid tenantId, Guid releaseId, CancellationToken ct);
    Task<AcceptanceProof> Accept(Guid tenantId, Guid releaseId, AcceptQuote input, CancellationToken ct);
    Task<AcceptanceProof> Evidence(Guid tenantId, Guid releaseId, CancellationToken ct);
}

public interface IQuotePrincipal
{
    Guid SessionUser { get; }
    Task<bool> IsEnabled(Guid userId, CancellationToken ct);
}

public interface IQuoteSeal
{
    string Protect(Guid tenant, Guid release, Guid user, string content);
    string Unprotect(Guid tenant, Guid release, Guid user, string content);
}
