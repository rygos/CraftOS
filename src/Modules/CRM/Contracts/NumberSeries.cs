using System.Text.Json.Serialization;

namespace CraftOS.CRM.Contracts.V1;

public sealed record CrmNumberSeriesView(string Kind, long Revision, string Mode, string Pattern,
    int Digits, long Next, string? Example, bool CanChange);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetCrmNumberSeries(long Revision, string? Mode, string? Pattern, int Digits,
    long? First, string? Reason);

public sealed record CrmNumberSeriesPreview(long Revision, long Minimum, long Next, string? Example);
public sealed record ClientNumberContinuation(long Revision, string Mode, string Pattern, int Digits,
    long CurrentNext, long ProposedNext);

public interface ICrmNumberSeries
{
    Task<CrmNumberSeriesView> NumberSeries(Guid tenantId, string kind, CancellationToken ct);
    Task<CrmNumberSeriesPreview> PreviewNumberSeries(Guid tenantId, string kind, SetCrmNumberSeries input, CancellationToken ct);
    Task<CrmNumberSeriesView> ConfigureNumberSeries(Guid tenantId, string kind, SetCrmNumberSeries input, CancellationToken ct);
}
