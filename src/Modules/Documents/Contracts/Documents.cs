using System.Text.Json.Serialization;

namespace CraftOS.Documents.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DocumentLinks(Guid CustomerId, Guid? PropertyId, Guid? ProjectId, Guid? EquipmentId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UploadDocument(DocumentLinks? Links, string? Title, bool Team, string? FileName, string? Format, byte[]? Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ClassifyDocument(long Revision, string? Category, DateOnly DocumentDate, Guid? ResponsibleUserId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompleteDocument(long Revision);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SubmitVersion(long Revision, Guid ParentId, string? Reason, string? FileName,
    string? Format, byte[]? Content);

public sealed record DocumentLabels(string Customer, string? Property, string? Project, string? Equipment);
public sealed record DocumentEntry(Guid Id, DocumentLinks Links, string Title, bool Team, long Revision,
    string? Category, DateOnly? DocumentDate, DateOnly? DueOn, bool Completed, bool AssignedToMe, DateTime CreatedAt,
    FileEntry File, bool CanClassify, bool CanRetry, bool CanComplete, bool CanEdit,
    bool Incoming, DocumentLabels? Labels = null);
public sealed record FileEntry(Guid Id, long Version, string FileName, string Format, int Size, string State,
    DateTime? CheckedAt, string? Digest, Guid? ParentId, string? Reason);
public sealed record VersionInfo(FileEntry File, DateTime CreatedAt, bool Recognized);
public sealed record VersionPage(VersionInfo[] Items, long? Before);
public sealed record Recognition(Guid VersionId, string Digest, string Text, int Confidence, int Pages,
    string Engine, DateTime CreatedAt);
public sealed record DocumentPage(DocumentEntry[] Items, Guid? Next, bool Edit, bool Classify, bool Team, bool Equipment);
public sealed record ReminderEntry(Guid Id, Guid DocumentId, DateOnly DueOn);
public sealed record ReminderPage(ReminderEntry[] Items, Guid? Next);
public sealed record DocumentContent(string Name, string ContentType, byte[] Content);

public sealed record DocumentMatch(Guid Id, string Title, Guid VersionId, long Version, string Source, string Excerpt);
public sealed record DocumentMatches(int Total, DocumentMatch[] Items);

public interface IDocuments
{
    Task<DocumentMatches> Search(Guid tenantId, string terms, int skip, int take, CancellationToken ct);
    Task<DocumentPage> List(Guid tenantId, Guid? customerId, Guid? propertyId, Guid? projectId,
        Guid? equipmentId, string? subject, bool intake, Guid? after, CancellationToken ct);
    Task<DocumentEntry> Upload(Guid tenantId, UploadDocument input, CancellationToken ct);
    Task<DocumentEntry> Read(Guid tenantId, Guid id, CancellationToken ct, bool intake = false);
    Task<DocumentEntry> Retry(Guid tenantId, Guid id, CancellationToken ct, Guid? versionId = null);
    Task<DocumentContent> Download(Guid tenantId, Guid id, CancellationToken ct, Guid? versionId = null);
    Task<VersionPage> History(Guid tenantId, Guid id, long? before, CancellationToken ct);
    Task<DocumentEntry> Submit(Guid tenantId, Guid id, SubmitVersion input, CancellationToken ct);
    Task<Recognition> Text(Guid tenantId, Guid id, Guid versionId, bool recognize, CancellationToken ct);
    Task<DocumentEntry> Classify(Guid tenantId, Guid id, ClassifyDocument input, CancellationToken ct);
    Task<DocumentEntry> Complete(Guid tenantId, Guid id, CompleteDocument input, CancellationToken ct);
    Task<ReminderPage> Reminders(Guid tenantId, Guid? after, CancellationToken ct);
}

// Implemented by the host. A source module must authorize each link in its own context.
public interface IDocumentTargets
{
    Task<DocumentLabels?> Describe(Guid tenantId, DocumentLinks links, bool requireActive, CancellationToken ct);
    Task<Guid> Responsible(Guid tenantId, Guid userId, CancellationToken ct);
}

public enum ScanOutcome { Clean, Rejected, Unavailable }
public interface IUploadScanner
{
    Task<ScanOutcome> Check(byte[] content, CancellationToken ct);
}

public sealed record ProcessedDocument(string State, string? Text = null, int Confidence = 0,
    int Pages = 0, string? Engine = null);
public interface IDocumentProcessor
{
    Task<ProcessedDocument> Process(string format, byte[] content, CancellationToken ct);
}

public sealed record StorageAddress(Guid TenantId, Guid DocumentId, Guid VersionId);
public interface IDocumentObjects
{
    Task Put(StorageAddress key, byte[] content, CancellationToken ct);
    Task<byte[]> Get(StorageAddress key, int size, CancellationToken ct);
}
