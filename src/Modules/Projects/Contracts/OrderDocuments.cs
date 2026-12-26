using System.Text.Json.Serialization;

namespace CraftOS.Projects.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetOrderSeries(long Revision, string? Pattern, int Digits, long First, string? Reason,
    string? Mode = null, string? Preview = null, bool Confirmed = false);

public sealed record SeriesPreview(long Minimum, long Next, string? Example, bool CanApply, string Digest);

public sealed record OrderSeriesView(long Revision, string Pattern, int Digits, long First, long Next,
    string? Example, bool CanChange, bool Licensed, DateTime? ChangedAt, Guid? ChangedBy, string? Reason, string Mode);

public sealed record ConfirmationLine(string Name, string Quantity, string Unit, string UnitNet, string Net,
    string? Package);
public sealed record OrderLetter(Guid OrderId, string Number, DateTime OrderedAt, string Company, string Header,
    string Recipient, string Title, string Language, long? QuoteRevision, string? Variant, string? Introduction,
    string? Currency, string? Net, ConfirmationLine[] Lines);
public sealed record OrderConfirmation(OrderLetter Letter, string Digest, DateTime? IssuedAt,
    Guid? IssuedBy, bool CanIssue, bool CanSend);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IssueConfirmation(string? Digest);

public interface IOrderDocuments
{
    Task<OrderSeriesView> Series(Guid tenantId, Guid companyId, CancellationToken ct);
    Task<SeriesPreview> Preview(Guid tenantId, Guid companyId, SetOrderSeries input, CancellationToken ct);
    Task<OrderSeriesView> Configure(Guid tenantId, Guid companyId, SetOrderSeries input, CancellationToken ct);
    Task<OrderConfirmation> Inspect(Guid tenantId, Guid customerId, Guid orderId, CancellationToken ct);
    Task<OrderConfirmation> Issue(Guid tenantId, Guid customerId, Guid orderId, IssueConfirmation input, CancellationToken ct);
}

public interface IConfirmationPrinter
{
    byte[] Print(OrderLetter letter, DateTime issuedAt);
}

public sealed record ProjectPerson(Guid UserId, string Name);
public sealed record ProjectMember(ProjectPerson Person, Guid MembershipId);

public interface IProjectSources
{
    Task<ProjectMember[]> Team(Guid tenant, Guid company, CancellationToken ct);
    Task<bool> CustomNumbers(Guid tenant, Guid company, CancellationToken ct);
}
