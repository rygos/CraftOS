using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace CraftOS.Identity;

// Internal purpose-specific proof, not an access credential. The caller must
// already be the actually authenticated and explicitly entitled personal
// voter. No public endpoint, no cross-person read or permission is created by
// these pure records/codec. Only a committed exact vote may later carry the
// opaque proof to the Identity verification adapter.
internal enum TransferSessionRecipient { Payroll = 1, Projects }
internal enum TransferSessionSide { Original = 1, New }
internal enum SessionGenerationEnd { Rotated = 1, Revoked, Invalidated }
internal enum TransferSessionValidity { Indeterminate, Current, Stale }

internal sealed record TransferSessionPurpose(Guid TenantId, Guid CompanyId, Guid BranchId,
    TransferSessionRecipient Recipient, TransferSessionSide Side, Guid RequestId, Guid VoteId,
    Guid AccountId, Guid MembershipId, Guid EmployeeId, Guid SessionId,
    string ExactBasisKey, string WorkplaceKey, long PermissionRevision)
{
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitUpper);
    internal bool Valid => TenantId != Guid.Empty && CompanyId != Guid.Empty && BranchId != Guid.Empty &&
        Enum.IsDefined(Recipient) && Enum.IsDefined(Side) && RequestId != Guid.Empty && VoteId != Guid.Empty &&
        RequestId != VoteId && AccountId != Guid.Empty && MembershipId != Guid.Empty && EmployeeId != Guid.Empty &&
        SessionId != Guid.Empty && PermissionRevision > 0 && Digest(ExactBasisKey) && Digest(WorkplaceKey);
}

// Metadata only: no bearer, digest, password, login label or device information.
// A real Identity repository must derive this from the source grant atomically;
// it must never accept it from a client or infer a legacy generation.
internal sealed record PersonalSessionGeneration(Guid AccountId, Guid SessionId, Guid GenerationId,
    DateTime GeneratedAt, DateTime ExpiresAt, DateTime AbsoluteEnd, DateTime? EndedAt, SessionGenerationEnd? End)
{
    internal bool Valid => AccountId != Guid.Empty && SessionId != Guid.Empty && GenerationId != Guid.Empty &&
        GeneratedAt.Kind == DateTimeKind.Utc && ExpiresAt.Kind == DateTimeKind.Utc && AbsoluteEnd.Kind == DateTimeKind.Utc &&
        GeneratedAt < ExpiresAt && ExpiresAt <= AbsoluteEnd && ((EndedAt is null) == (End is null)) &&
        (EndedAt is null || EndedAt.Value.Kind == DateTimeKind.Utc && EndedAt.Value >= GeneratedAt && Enum.IsDefined(End!.Value));

    internal bool UsableFor(Guid account, Guid session, DateTime serverNow) => Valid && End is null &&
        AccountId == account && SessionId == session && serverNow.Kind == DateTimeKind.Utc &&
        serverNow >= GeneratedAt && serverNow < ExpiresAt && serverNow < AbsoluteEnd;
}

// Private Identity lookup reference recovered from a protected, exact
// committed vote. The expected generation ID is never a public lookup key.
internal sealed record TransferSessionWitness(TransferSessionPurpose Purpose, Guid GenerationId, DateTime CapturedAt)
{
    internal bool ValidAt(DateTime serverNow) => Purpose is { Valid: true } && GenerationId != Guid.Empty &&
        CapturedAt.Kind == DateTimeKind.Utc && serverNow.Kind == DateTimeKind.Utc && CapturedAt <= serverNow;

    // No false stale from absence, mismatch, malformed history, clock rollback,
    // invalidated metadata, or a failed database/keyring check. A terminal row
    // from an actual rotation/revocation or exact expiry is genuine evidence.
    internal TransferSessionValidity Evaluate(PersonalSessionGeneration? row, DateTime serverNow)
    {
        if (!ValidAt(serverNow) || row is not { Valid: true } ||
            (row.AccountId, row.SessionId, row.GenerationId) != (Purpose.AccountId, Purpose.SessionId, GenerationId) ||
            CapturedAt < row.GeneratedAt || CapturedAt >= row.ExpiresAt || CapturedAt >= row.AbsoluteEnd ||
            row.EndedAt is DateTime end && (end < CapturedAt || end > serverNow || row.End == SessionGenerationEnd.Invalidated))
            return TransferSessionValidity.Indeterminate;
        if (row.End is SessionGenerationEnd.Revoked or SessionGenerationEnd.Rotated ||
            serverNow >= row.ExpiresAt || serverNow >= row.AbsoluteEnd)
            return TransferSessionValidity.Stale;
        return row.UsableFor(Purpose.AccountId, Purpose.SessionId, serverNow)
            ? TransferSessionValidity.Current : TransferSessionValidity.Indeterminate;
    }
}

// Purpose separated from every other login, recovery, offline or factor
// ticket. Minting has no durable side-effect and does not authorize anything:
// store only with the actual vote in its transaction under the shared
// generation lock. Never return the protected proof through an HTTP API.
internal sealed class PeriodTransferSessionProof(IDataProtectionProvider keys)
{
    private const int MaxProofLength = 16_384;
    private readonly IDataProtector protector = keys.CreateProtector("CraftOS.Identity.PeriodTransferVote.v1");

    internal string? TrySeal(TransferSessionPurpose purpose, PersonalSessionGeneration? generation, DateTime serverNow)
    {
        if (!purpose.Valid || generation is null || !generation.UsableFor(purpose.AccountId, purpose.SessionId, serverNow))
            return null;
        var witness = new TransferSessionWitness(purpose, generation.GenerationId, serverNow);
        try
        {
            var proof = protector.Protect(JsonSerializer.Serialize(witness));
            return proof.Length <= MaxProofLength ? proof : null;
        }
        catch (CryptographicException) { return null; }
    }

    // expected must come from the trusted persisted exact vote, not from a
    // request body. This codec is not the eventual authorization gate: the
    // actual current caller, recipient-side permission, journal and locks are
    // all verified by the future internal Identity/TimeTracking adapter.
    internal TransferSessionWitness? TryOpen(string? proof, TransferSessionPurpose expected, DateTime serverNow)
    {
        if (proof is not { Length: > 0 and <= MaxProofLength } || !expected.Valid || serverNow.Kind != DateTimeKind.Utc)
            return null;
        try
        {
            var witness = JsonSerializer.Deserialize<TransferSessionWitness>(protector.Unprotect(proof));
            return witness is not null && witness.ValidAt(serverNow) && witness.Purpose == expected ? witness : null;
        }
        catch (Exception e) when (e is CryptographicException or JsonException or FormatException or ArgumentException)
        {
            return null;
        }
    }
}
