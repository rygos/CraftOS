using System.Text.Json.Serialization;

namespace CraftOS.Billing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TaxWindow(DateOnly Through, string Source, string Regime, [property: JsonRequired] bool RequireOrderReference,
    long? ReplacesRevision = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TaxSelection(int Position, [property: JsonRequired] int BasisPoints, string Cost);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReverseProof(string VatId, string Certificate, DateOnly From, DateOnly Through,
    [property: JsonRequired] bool RecipientChecked);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TaxDraft(string Mode, TaxSelection[] Lines, string Reason,
    [property: JsonRequired] bool Confirmed, string? Exemption = null, ReverseProof? Reverse = null);

public sealed record TaxGroup(string Category, string Rate, string Net, string Tax, string? LegalText);
public sealed record LaborCosts(string Net, string Tax, string Gross, int[] Positions);
public sealed record TaxAssessment(TaxDraft Selection, TaxGroup[] Groups, LaborCosts? Labor, Guid CheckedBy, DateTime CheckedAt);
public sealed record TaxAudit(long RuleRevision, string Mode, string? Reason, string Gross, int[] LaborPositions);
