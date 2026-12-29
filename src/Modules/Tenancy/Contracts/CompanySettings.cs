namespace CraftOS.Tenancy.Contracts.V1;

public interface ICompanyFeatures
{
    bool Licensed(Guid tenantId, Guid companyId, string code);
    bool SyntheticProfiles { get; }
}

public interface INumberRules
{
    string? Prefix(string? value);
    string? Format(string prefix, long sequence, string separator = "-", int digits = 6);
}

public sealed record RuleVersion(string Country, string Version, DateOnly From, DateOnly Until,
    int StandardRateBasisPoints, string Currency, string Evidence, string Review, string Purpose);
public sealed record LetterheadView(Guid Id, string Lines);
public sealed record SeriesView(Guid Id, string Prefix, long Next, Guid LetterheadId, string Profile, long Edition,
    string Mode, string Separator, int Digits, long Start, string? ChangeReason);
public sealed record NumberingChange(string? Mode, string? Separator, int Digits, long ConfirmedNext, string? Reason);
public sealed record ModuleView(string Code, bool Licensed, bool Enabled);
public sealed record CompanySetup(long Revision, Guid CompanyId, ModuleView[] Modules, LetterheadView[] Letterheads,
    SeriesView[] Series, RuleVersion[] Profiles);
public sealed record ConfiguredDocument(Guid Id, long Edition, long Sequence, string Number, DateOnly DocumentDate, string Company,
    string Letterhead, string Title, long NetCents, long TaxCents, long GrossCents, RuleVersion Profile, string Rounding);
public sealed record DocumentResult(long Revision, ConfiguredDocument Document);

public interface ICompanySettings
{
    Task<CompanySetup> ReadSetup(Guid tenantId, Guid companyId, CancellationToken ct);
    Task<CompanySetup> SetModule(Guid tenantId, Guid companyId, long revision, string module, bool enabled, CancellationToken ct);
    Task<CompanySetup> AddLetterhead(Guid tenantId, Guid companyId, long revision, string? lines, CancellationToken ct);
    Task<CompanySetup> SaveSeries(Guid tenantId, Guid companyId, long revision, Guid? id, string? prefix,
        long next, Guid letterheadId, string? profile, NumberingChange? numberingChange, CancellationToken ct);
    Task<DocumentResult> IssueDocument(Guid tenantId, Guid companyId, Guid seriesId, long edition, Guid requestId, DateOnly date,
        string? title, long netCents, string? manualNumber, CancellationToken ct);
    Task<ConfiguredDocument> ArchiveCopy(Guid tenantId, Guid companyId, Guid documentId, CancellationToken ct);
    Task<ConfiguredDocument[]> Documents(Guid tenantId, Guid companyId, Guid seriesId, long? before, CancellationToken ct);
}
