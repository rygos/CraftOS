using System.Text.Json.Serialization;

namespace CraftOS.Catalog.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AssemblyInput(string? Name, string? Reason, PartInput[]? Parts, SampleInput[]? Samples);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewAssembly(string? Number, string? Kind, string? Unit, Guid? VariantId, AssemblyInput? Contents,
    Guid? RequestId = null, long? NumberSeriesRevision = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviseAssembly(long Revision, AssemblyInput? Contents);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PartInput(string? Quantity, Guid? VariantId, string? Pack, Guid? ChildEditionId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SampleInput(string? Quantity, string? Minutes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ResolveAssembly(Guid EditionId, string? Quantity);

public sealed record AssemblyRow(Guid Id, Guid EditionId, string Number, string Name, string Kind,
    string Unit, long Revision, Guid? VariantId);
public sealed record AssemblyPage(AssemblyRow[] Items, Guid? Next, bool Edit, bool EditLabor);
public sealed record PartView(string Quantity, ProductLink? Material, string? Pack, AssemblyRow? Child);
public sealed record MeasuredTime(string Quantity, string Minutes);
public sealed record AssemblyView(AssemblyRow Item, string Reason, DateTime OccurredAt, string Rule,
    PartView[] Parts, MeasuredTime[] Samples, string? MinutesPerUnit, ProductLink? AppliesTo);
public sealed record VersionPage(AssemblyRow[] Items, long? BeforeRevision);
public sealed record MaterialTotal(ProductLink Variant, string Unit, string Quantity, string? ProductName = null);
public sealed record LaborTotal(AssemblyRow Service, string Quantity, string MinutesPerUnit, string Minutes);
public sealed record AssemblyTotals(AssemblyRow Root, string Quantity, MaterialTotal[] Materials, LaborTotal[] Services,
    string TotalMinutes, string Rule);


public sealed record AssemblyNumberSeriesView(string Kind, long Revision, string Mode,
    string? Pattern, int? Digits, long? Next, string? Example, bool CanChange);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetAssemblyNumberSeries(long Revision, string? Mode, string? Pattern, int Digits,
    long? First, string? PreviewToken = null, string? Reason = null);

public sealed record AssemblyNumberSeriesPreview(long Revision, long Minimum, long Next,
    string? Example, string Token);

public interface IAssemblyNumberSeries
{
    Task<AssemblyNumberSeriesView> NumberSeries(Guid tenantId, CancellationToken ct);
    Task<AssemblyNumberSeriesPreview> PreviewNumberSeries(Guid tenantId, SetAssemblyNumberSeries input, CancellationToken ct);
    Task<AssemblyNumberSeriesView> ConfigureNumberSeries(Guid tenantId, SetAssemblyNumberSeries input, CancellationToken ct);
}

public interface IAssemblies
{
    Task<AssemblyPage> List(Guid tenantId, string? number, Guid? after, CancellationToken ct);
    Task<AssemblyView> Read(Guid tenantId, Guid id, Guid? editionId, CancellationToken ct);
    Task<VersionPage> Versions(Guid tenantId, Guid id, long? beforeRevision, CancellationToken ct);
    Task<AssemblyView> Create(Guid tenantId, NewAssembly input, CancellationToken ct);
    Task<AssemblyView> Revise(Guid tenantId, Guid id, ReviseAssembly input, CancellationToken ct);
    Task<AssemblyTotals> Resolve(Guid tenantId, Guid id, ResolveAssembly input, CancellationToken ct);
}
