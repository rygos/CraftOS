using System.Text.Json.Serialization;

namespace CraftOS.Documents.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PublishForm(Guid? Id, long Edition, string? Name, Guid LetterheadId, string? Brand,
    string? Color, string? Body, string? Logo = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PublishField(string? Code, long Edition, string? Label, string? Value, string? Access);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PrintForm(long Edition, string? Recipient, string? Subject, DateOnly Date, string? Message);

public sealed record HeaderOption(Guid Id, string Lines);
public sealed record FormSource(Guid Id, string Name, string? LegalForm, string? Seat, long Revision,
    bool Enabled, HeaderOption[] Headers);
public sealed record FormSummary(Guid Id, long Edition, string Name, string Brand, string Color, bool Available);
public sealed record FormDetails(Guid Id, long Edition, string Name, Guid LetterheadId, string Brand, string Color,
    string Body, bool NeedsMessage, bool Available, string? Logo = null);
public sealed record FieldOption(string Code, long Edition, string Label, string Value, string Access);
public sealed record FormPage(bool Enabled, bool Manage, bool Print, FormSummary[] Items, Guid? Next,
    HeaderOption[] Headers, FieldOption[] Fields);
public sealed record PrintedPage(string Company, string Header, string Brand, string Color,
    string Recipient, string Subject, DateOnly Date, string Content, string? Logo = null);

public interface IFormSources
{
    Task<FormSource> Company(Guid tenantId, Guid companyId, Guid? headerId, CancellationToken ct);
}

public interface IFormRules
{
    string[] Variables(string body);
    string Resolve(string body, IReadOnlyDictionary<string, string> values);
}

public interface IPdfPrinter
{
    byte[] Create(PrintedPage page);
}

public interface IForms
{
    Task<FormPage> List(Guid tenantId, Guid companyId, Guid? after, CancellationToken ct);
    Task<FormDetails> Read(Guid tenantId, Guid companyId, Guid id, CancellationToken ct);
    Task<FormDetails> Publish(Guid tenantId, Guid companyId, PublishForm input, CancellationToken ct);
    Task<FieldOption> Field(Guid tenantId, Guid companyId, PublishField input, CancellationToken ct);
    Task CheckQuoteEdition(Guid tenantId, Guid companyId, Guid id, long edition, CancellationToken ct);
    Task<PrintedPage> PrepareQuote(Guid tenantId, Guid companyId, Guid id, PrintForm input, bool english, CancellationToken ct);
    Task<DocumentContent> Print(Guid tenantId, Guid companyId, Guid id, PrintForm input, CancellationToken ct);
}
