using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CraftOS.TimeTracking;

// Internal neutral HR snapshot, supplied only by a future authoritative
// server port under the personnel/membership locks. Missing, ambiguous or
// unavailable current metadata is never evidence of a change.
internal sealed record TransferVoteWorkplaceHead(Guid TenantId, Guid CompanyId, Guid EmployeeId,
    Guid? MembershipId, Guid? BranchId, Guid? TeamId, long Revision, bool Active)
{
    internal bool StructurallyValid => TenantId != Guid.Empty && CompanyId != Guid.Empty &&
        EmployeeId != Guid.Empty && Revision > 0 && MembershipId != Guid.Empty &&
        BranchId != Guid.Empty && TeamId != Guid.Empty;

    // Same exact v1 stamp as the HR own-workplace port. The separately
    // recorded team and revision remain part of the immutable vote purpose.
    internal string? Stamp()
    {
        if (!StructurallyValid || !Active || MembershipId is not Guid member || BranchId is not Guid branch)
            return null;
        var material = FormattableString.Invariant(
            $"CraftOS workplace v1/{TenantId:D}/{CompanyId:D}/{member:D}/{EmployeeId:D}/{branch:D}/{Revision}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }
}

// This is a key for an immutable decision and its exact original basis, not
// a receipt or authorization. No personal session identifier, generation,
// bearer or credential digest is carried outside the future Identity-owned
// protected witness. Ticks retain exact UTC instants (no display rounding).
internal sealed record TransferVoteProofPurpose(Guid TenantId, Guid CompanyId, Guid RequestId,
    PeriodRecipient Recipient, TransferSide Side, Guid VoteId, TransferVote Vote, long DecidedAtUtcTicks,
    Guid AccountId, Guid MembershipId, Guid EmployeeId, Guid BranchId, Guid? TeamId,
    long WorkplaceRevision, string WorkplaceKey, long PermissionRevision, string BasisKey)
{
    internal bool Valid => TenantId != Guid.Empty && CompanyId != Guid.Empty &&
        RequestId != Guid.Empty && VoteId != Guid.Empty && RequestId != VoteId &&
        Recipient is PeriodRecipient.Payroll or PeriodRecipient.Projects &&
        Enum.IsDefined(Side) && Enum.IsDefined(Vote) &&
        DecidedAtUtcTicks >= DateTime.MinValue.Ticks && DecidedAtUtcTicks <= DateTime.MaxValue.Ticks &&
        AccountId != Guid.Empty && MembershipId != Guid.Empty && EmployeeId != Guid.Empty &&
        BranchId != Guid.Empty && TeamId != Guid.Empty && WorkplaceRevision > 0 && PermissionRevision > 0 &&
        PeriodResponsibilityTransfer.Digest(WorkplaceKey) && PeriodResponsibilityTransfer.Digest(BasisKey);
}

internal sealed record TransferVoteProofKey(TransferVoteProofPurpose Purpose, string ProtectedWitnessKey)
{
    // A later Identity receipt plus current independently proven authority
    // is required. This pure pending key can never count as a second vote or
    // itself justify a controlled restart.
    internal bool CountsForAuthorization => false;
}

// A neutral metadata comparison deliberately cannot be substituted for an
// actual session/authority witness or a verified committed proof.
internal enum TransferWorkplaceComparison { Indeterminate, Exact, Changed }

internal static class PeriodTransferVoteProofKey
{
    private const int MaxProtectedWitnessLength = 16_384;

    internal static TransferVoteProofPurpose? Prepare(PeriodTransferDecision? decision,
        TransferVoteWorkplaceHead? head, bool authoritativeUnique, DateTime serverNow)
    {
        if (!authoritativeUnique || decision is null || decision.Request is not { Valid: true } request ||
            head is not { StructurallyValid: true, Active: true } || !Historical(decision, serverNow))
            return null;
        var signer = decision.Signer;
        var place = signer.Workplace;
        if ((head.TenantId, head.CompanyId, head.EmployeeId, head.MembershipId, head.BranchId) !=
            (place.TenantId, place.CompanyId, place.EmployeeId, (Guid?)place.MembershipId, (Guid?)place.BranchId) ||
            head.Stamp() != place.WorkplaceStamp)
            return null;
        return new(place.TenantId, place.CompanyId, request.Id, request.Basis.Original.Delivery.Recipient,
            decision.Side, decision.Id, decision.Vote, decision.DecidedAt.Ticks,
            place.AccountId, place.MembershipId, place.EmployeeId, place.BranchId, head.TeamId,
            head.Revision, place.WorkplaceStamp, signer.PermissionRevision, Basis(request));
    }

    private static bool Historical(PeriodTransferDecision? decision, DateTime serverNow) =>
        decision is { Request: { Valid: true } request } && serverNow.Kind == DateTimeKind.Utc &&
        PeriodResponsibilityTransfer.ValidHistoricalJournal(request, new PeriodTransferJournal(request,
            [decision], null, ImmutableHashSet.Create(request.Id, decision.Id), false), serverNow);

    // Check an already committed immutable historic key against its actual
    // stored decision. This does not resolve or validate today's prior signer.
    // The historical revision/team are the frozen neutral fields in the key.
    internal static bool MatchesHistoricalDecision(TransferVoteProofPurpose? expected,
        PeriodTransferDecision? decision, DateTime serverNow)
    {
        if (expected is not { Valid: true } || decision is null || !Historical(decision, serverNow))
            return false;
        var request = decision.Request;
        var signer = decision.Signer;
        var place = signer.Workplace;
        var historicalHead = new TransferVoteWorkplaceHead(place.TenantId, place.CompanyId, place.EmployeeId,
            place.MembershipId, place.BranchId, expected.TeamId, expected.WorkplaceRevision, true);
        return (expected.TenantId, expected.CompanyId, expected.RequestId, expected.Recipient,
                expected.Side, expected.VoteId, expected.Vote, expected.DecidedAtUtcTicks,
                expected.AccountId, expected.MembershipId, expected.EmployeeId, expected.BranchId,
                expected.PermissionRevision, expected.WorkplaceKey, expected.BasisKey) ==
            (place.TenantId, place.CompanyId, request.Id, request.Basis.Original.Delivery.Recipient,
                decision.Side, decision.Id, decision.Vote, decision.DecidedAt.Ticks,
                place.AccountId, place.MembershipId, place.EmployeeId, place.BranchId,
                signer.PermissionRevision, place.WorkplaceStamp, Basis(request))
            && historicalHead.Stamp() == expected.WorkplaceKey;
    }

    // Only bounded ASCII transport shape and exact byte binding. Identity
    // must independently open and verify the actual protected purpose.
    internal static string? ProtectedKey(string? protectedWitness)
    {
        if (protectedWitness is not { Length: > 0 and <= MaxProtectedWitnessLength } ||
            protectedWitness.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_'))
            return null;
        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(protectedWitness)));
    }

    internal static TransferVoteProofKey? Bind(PeriodTransferDecision? decision,
        TransferVoteWorkplaceHead? head, bool authoritativeUnique, string? protectedWitness, DateTime serverNow)
    {
        var key = ProtectedKey(protectedWitness);
        if (key is null) return null;
        var purpose = Prepare(decision, head, authoritativeUnique, serverNow);
        return purpose is null ? null : new(purpose, key);
    }

    // Compare the entire authoritative current snapshot. A higher genuine
    // revision for this exact same employee is evidence of change even if
    // now detached/inactive. A regressed revision, missing/ambiguous row or
    // different same-revision metadata is indeterminate, NOT stale.
    internal static TransferWorkplaceComparison CompareAuthoritativeHead(TransferVoteProofPurpose? expected,
        TransferVoteWorkplaceHead? current, bool authoritativeUnique)
    {
        if (!authoritativeUnique || expected is not { Valid: true } ||
            current is not { StructurallyValid: true } ||
            (current.TenantId, current.CompanyId, current.EmployeeId) !=
            (expected.TenantId, expected.CompanyId, expected.EmployeeId) ||
            current.Revision < expected.WorkplaceRevision)
            return TransferWorkplaceComparison.Indeterminate;
        if (current.Revision > expected.WorkplaceRevision) return TransferWorkplaceComparison.Changed;
        return current.Active && current.MembershipId == expected.MembershipId &&
            current.BranchId == expected.BranchId && current.TeamId == expected.TeamId &&
            current.Stamp() == expected.WorkplaceKey
            ? TransferWorkplaceComparison.Exact : TransferWorkplaceComparison.Indeterminate;
    }

    // Stable, domain-separated UTF-8 compact JSON array. Field order is
    // explicit and independent of reflection, culture, platform time zone
    // and object serialization settings. All nullable fields retain null,
    // never a default/empty identifier. No projection payload or time total.
    internal static string? PurposeKey(TransferVoteProofPurpose? purpose)
    {
        if (purpose is not { Valid: true } valid) return null;
        return Hash(writer =>
        {
            writer.WriteStartArray();
            writer.WriteStringValue("CraftOS.TimeTracking.TransferVotePurpose.v1");
            writer.WriteStringValue(valid.TenantId);
            writer.WriteStringValue(valid.CompanyId);
            writer.WriteStringValue(valid.RequestId);
            writer.WriteNumberValue((int)valid.Recipient);
            writer.WriteNumberValue((int)valid.Side);
            writer.WriteStringValue(valid.VoteId);
            writer.WriteNumberValue((int)valid.Vote);
            writer.WriteNumberValue(valid.DecidedAtUtcTicks);
            writer.WriteStringValue(valid.AccountId);
            writer.WriteStringValue(valid.MembershipId);
            writer.WriteStringValue(valid.EmployeeId);
            writer.WriteStringValue(valid.BranchId);
            NullableGuid(writer, valid.TeamId);
            writer.WriteNumberValue(valid.WorkplaceRevision);
            writer.WriteStringValue(valid.WorkplaceKey);
            writer.WriteNumberValue(valid.PermissionRevision);
            writer.WriteStringValue(valid.BasisKey);
            writer.WriteEndArray();
        });
    }

    private static string Basis(PeriodTransferRequest request) => Hash(writer =>
    {
        writer.WriteStartArray();
        writer.WriteStringValue("CraftOS.TimeTracking.TransferRequestBasis.v1");
        writer.WriteStringValue(request.Id);
        writer.WriteNumberValue(request.RequestedAt.Ticks);
        WritePin(writer, request.Basis.Original);
        WritePin(writer, request.Basis.Successor);
        WriteWorkplace(writer, request.Basis.CurrentApplicant);
        if (request.Basis.Head is { } head)
        {
            writer.WriteStartArray();
            writer.WriteStringValue(head.TenantId);
            writer.WriteStringValue(head.CompanyId);
            writer.WriteNumberValue((int)head.Recipient);
            writer.WriteStringValue(head.SeriesId);
            writer.WriteStringValue(head.Month);
            writer.WriteStringValue(head.PeriodId);
            writer.WriteNumberValue(head.Version);
            writer.WriteStringValue(head.ReceiptId);
            writer.WriteEndArray();
        }
        else writer.WriteNullValue();
        writer.WriteEndArray();
    });

    private static string Hash(Action<Utf8JsonWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            write(writer);
            writer.Flush();
        }
        return Convert.ToHexString(SHA256.HashData(buffer.ToArray()));
    }

    private static void NullableGuid(Utf8JsonWriter writer, Guid? id)
    {
        if (id is Guid value) writer.WriteStringValue(value); else writer.WriteNullValue();
    }

    private static void WriteWorkplace(Utf8JsonWriter writer, TransferWorkplace workplace)
    {
        writer.WriteStartArray();
        writer.WriteStringValue(workplace.TenantId);
        writer.WriteStringValue(workplace.CompanyId);
        writer.WriteStringValue(workplace.BranchId);
        writer.WriteStringValue(workplace.AccountId);
        writer.WriteStringValue(workplace.MembershipId);
        writer.WriteStringValue(workplace.EmployeeId);
        writer.WriteStringValue(workplace.WorkplaceStamp);
        writer.WriteEndArray();
    }

    private static void WritePin(Utf8JsonWriter writer, TransferDeliveryPin pin)
    {
        var delivery = pin.Delivery;
        writer.WriteStartArray();
        writer.WriteStringValue(delivery.TenantId);
        writer.WriteStringValue(delivery.CompanyId);
        writer.WriteStringValue(delivery.PeriodId);
        writer.WriteNumberValue((int)delivery.Recipient);
        writer.WriteStringValue(delivery.BranchId);
        writer.WriteStringValue(delivery.EmployeeId);
        writer.WriteStringValue(delivery.ApplicantId);
        writer.WriteStringValue(delivery.ApplicantMembershipId);
        writer.WriteStringValue(delivery.Month);
        writer.WriteNumberValue(delivery.Version);
        NullableGuid(writer, delivery.PreviousId);
        writer.WriteStringValue(delivery.SourceKey);
        writer.WriteStringValue(pin.SeriesId);
        writer.WriteNumberValue(pin.ContractVersion);
        writer.WriteStringValue(pin.PayloadKey);
        writer.WriteStringValue(pin.ApprovalRequestId);
        writer.WriteEndArray();
    }
}
