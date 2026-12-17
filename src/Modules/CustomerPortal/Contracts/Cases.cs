using System.Text.Json.Serialization;

namespace CraftOS.CustomerPortal.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ShareCase(Guid UserId, string? Label);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RateCase(int Score, string? Comment);

public sealed record CaseLink(Guid Id, Guid UserId, string Label, DateTime SharedAt);
public sealed record MyCase(Guid Id, string Label, DateTime SharedAt, bool Rated);
public sealed record MyCases(MyCase[] Items, Guid? Next);
public sealed record CaseResponse(Guid OrderId, Guid CompanyId, int Score, string? Comment, DateTime SubmittedAt);
public sealed record CaseResults(CaseResponse[] Items, long Count, long Stars, Guid? Next);

public interface IPortalPrincipal
{
    Guid SessionUser { get; }
    Task<bool> IsEnabled(Guid userId, CancellationToken ct);
}

public interface ICustomerCases
{
    Task<CaseLink> Share(Guid tenantId, Guid customerId, Guid orderId, ShareCase input, CancellationToken ct);
    Task<CaseLink[]> Releases(Guid tenantId, Guid customerId, Guid orderId, CancellationToken ct);
    Task Revoke(Guid tenantId, Guid customerId, Guid orderId, Guid grantId, CancellationToken ct);
    Task<MyCases> List(Guid tenantId, Guid? after, CancellationToken ct);
    Task Rate(Guid tenantId, Guid grantId, RateCase input, CancellationToken ct);
    Task<CaseResults> Results(Guid tenantId, Guid customerId, Guid? after, CancellationToken ct);
}
