using System.Text.Json.Serialization;

namespace CraftOS.Catalog.Contracts.V1;

public sealed record DirectorySeries(string Kind, long Revision, string Mode, string Pattern, int Digits,
    long Next, string? Example, bool CanChange);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetDirectorySeries(long Revision, string? Mode, string? Pattern, int Digits, long? First,
    string? Reason, long? ExpectedNext = null, bool Confirmed = false);

public sealed record DirectorySeriesPreview(long Revision, long CurrentNext, long Minimum, long Next, string? Example);

public sealed record DirectoryContinuation(string Kind, long Revision, long CurrentNext, long ProposedNext);
