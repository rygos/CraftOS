using System.Globalization;
using System.Text;

namespace CraftOS.Integrations;

// Pure internal contract. The caller must establish the scope and access separately.
// External keys are exact, opaque identifiers, never names, credentials or access proofs.
public static class FeedbackSourceV1
{
    public const string Contract = "craftos.feedback-source/1";
    public const int MaxIdBytes = 128;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public enum CompletionKind
    {
        OrderCompleted = 1,
        ProjectCompleted = 2,
        InstallationCompleted = 3,
        InvoiceCreated = 4,
        InvoicePaid = 5,
        MaintenanceCompleted = 6,
        ServiceCompleted = 7
    }

    public enum Relation
    {
        Distinct,
        Repeat,
        Conflict
    }

    public sealed record Scope
    {
        public Guid TenantId { get; }
        public Guid CompanyId { get; }
        public Guid ConnectorInstanceId { get; }

        public Scope(Guid tenantId, Guid companyId, Guid connectorInstanceId)
        {
            TenantId = Required(tenantId, nameof(tenantId));
            CompanyId = Required(companyId, nameof(companyId));
            ConnectorInstanceId = Required(connectorInstanceId, nameof(connectorInstanceId));
        }

        public override string ToString() => nameof(Scope);
    }

    // The completion kind determines the meaning of the record ID. Both record and
    // event IDs are part of the key; global uniqueness of a provider event is not assumed.
    public sealed record Key
    {
        public Scope Source { get; }
        public CompletionKind Kind { get; }
        public string RecordId { get; }
        public string EventId { get; }

        public Key(Scope source, CompletionKind kind, string? recordId, string? eventId)
        {
            ArgumentNullException.ThrowIfNull(source);
            if (kind is not (CompletionKind.OrderCompleted or CompletionKind.ProjectCompleted or
                CompletionKind.InstallationCompleted or CompletionKind.InvoiceCreated or
                CompletionKind.InvoicePaid or CompletionKind.MaintenanceCompleted or CompletionKind.ServiceCompleted))
                throw new ArgumentException("Unsupported completion kind.", nameof(kind));
            Source = source;
            Kind = kind;
            RecordId = OpaqueId(recordId, nameof(recordId));
            EventId = OpaqueId(eventId, nameof(eventId));
        }

        public override string ToString() => nameof(Key);
    }

    public sealed record Completion
    {
        public string Version => Contract;
        public Key Identity { get; }
        public DateTimeOffset OccurredAtUtc { get; }

        public Completion(string? version, Key identity, DateTimeOffset occurredAtUtc)
        {
            if (!StringComparer.Ordinal.Equals(version, Contract))
                throw new ArgumentException("Unsupported feedback source contract.", nameof(version));
            ArgumentNullException.ThrowIfNull(identity);
            // Do not infer the sender's zone, convert offsets, round or consult a clock.
            if (occurredAtUtc.Offset != TimeSpan.Zero ||
                occurredAtUtc == DateTimeOffset.MinValue || occurredAtUtc == DateTimeOffset.MaxValue)
                throw new ArgumentException("Expected a non-sentinel UTC timestamp.", nameof(occurredAtUtc));
            Identity = identity;
            OccurredAtUtc = occurredAtUtc;
        }

        public override string ToString() => nameof(Completion);
    }

    // Compares two immutable values only. This does not claim atomic or durable
    // deduplication, nor does it register, queue or dispatch anything.
    public static Relation Classify(Completion existing, Completion incoming)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(incoming);
        // Record equality uses exact Guid values and ordinal string equality.
        if (existing.Identity != incoming.Identity) return Relation.Distinct;
        return existing.OccurredAtUtc == incoming.OccurredAtUtc ? Relation.Repeat : Relation.Conflict;
    }

    private static Guid Required(Guid value, string parameter) =>
        value != Guid.Empty ? value : throw new ArgumentException("Missing source identity.", parameter);

    // Reject malformed UTF-16, non-NFC forms, whitespace, the pinned default
    // ignorables and the categories below; bound even before UTF-8 conversion.
    // Preserve every accepted character exactly (including case). Never trim,
    // normalize or truncate.
    private static string OpaqueId(string? value, string parameter)
    {
        ArgumentException Invalid() => new("Invalid opaque source identifier.", parameter);
        if (value is null || value.Length is 0 or > MaxIdBytes) throw Invalid();
        try
        {
            if (StrictUtf8.GetByteCount(value) > MaxIdBytes ||
                !value.IsNormalized(NormalizationForm.FormC)) throw Invalid();
        }
        catch (EncoderFallbackException)
        {
            throw Invalid();
        }

        foreach (var rune in value.EnumerateRunes())
            if (DefaultIgnorable(rune) || Rune.IsWhiteSpace(rune) || Rune.GetUnicodeCategory(rune) is
                UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.PrivateUse or
                UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate)
                throw Invalid();
        return value;
    }

    // Unicode 17.0.0, DerivedCoreProperties.txt: Default_Ignorable_Code_Point.
    // Adjacent property ranges are merged; deliberately pin this V1 rejection
    // set rather than letting a Unicode data update silently change the contract.
    // https://www.unicode.org/Public/17.0.0/ucd/DerivedCoreProperties.txt
    private static bool DefaultIgnorable(Rune rune) => rune.Value is
        0x00AD or
        0x034F or
        0x061C or
        (>= 0x115F and <= 0x1160) or
        (>= 0x17B4 and <= 0x17B5) or
        (>= 0x180B and <= 0x180F) or
        (>= 0x200B and <= 0x200F) or
        (>= 0x202A and <= 0x202E) or
        (>= 0x2060 and <= 0x206F) or
        0x3164 or
        (>= 0xFE00 and <= 0xFE0F) or
        0xFEFF or
        0xFFA0 or
        (>= 0xFFF0 and <= 0xFFF8) or
        (>= 0x1BCA0 and <= 0x1BCA3) or
        (>= 0x1D173 and <= 0x1D17A) or
        (>= 0xE0000 and <= 0xE0FFF);
}
