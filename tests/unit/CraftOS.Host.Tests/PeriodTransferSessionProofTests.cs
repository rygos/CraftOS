using System.Text.Json;
using CraftOS.Identity;
using Microsoft.AspNetCore.DataProtection;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PeriodTransferSessionProofTests
{
    private static Guid Id() => Guid.NewGuid();
    private static readonly DateTime Now = new(2026, 12, 23, 16, 0, 0, DateTimeKind.Utc);
    private static TransferSessionPurpose Purpose() => new(Id(), Id(), Id(), TransferSessionRecipient.Payroll,
        TransferSessionSide.Original, Id(), Id(), Id(), Id(), Id(), Id(), new string('A', 64), new string('B', 64), 7);
    private static PersonalSessionGeneration Generation(TransferSessionPurpose purpose) => new(purpose.AccountId,
        purpose.SessionId, Id(), Now.AddSeconds(-1), Now.AddMinutes(2), Now.AddHours(11), null, null);

    [Fact]
    public void ExactOwnCurrentGenerationYieldsOnlyPurposeProtectedOpaqueProof()
    {
        var purpose = Purpose(); var generation = Generation(purpose);
        var codec = new PeriodTransferSessionProof(new EphemeralDataProtectionProvider());
        var proof = Assert.IsType<string>(codec.TrySeal(purpose, generation, Now));
        Assert.DoesNotContain(generation.GenerationId.ToString(), proof);
        Assert.DoesNotContain(purpose.AccountId.ToString(), proof);
        var witness = Assert.IsType<TransferSessionWitness>(codec.TryOpen(proof, purpose, Now));
        Assert.Equal(purpose, witness.Purpose); Assert.Equal(generation.GenerationId, witness.GenerationId);
        Assert.Equal(Now, witness.CapturedAt);
        Assert.Equal(TransferSessionValidity.Current, witness.Evaluate(generation, Now));
        Assert.Equal(TransferSessionValidity.Current, witness.Evaluate(generation, generation.ExpiresAt.AddTicks(-1)));
        Assert.Equal(TransferSessionValidity.Stale, witness.Evaluate(generation, generation.ExpiresAt));
        Assert.Equal(TransferSessionValidity.Stale, witness.Evaluate(generation, generation.ExpiresAt.AddTicks(1)));
    }

    [Fact]
    public void ChangedRequestVoteRecipientSideRoutePersonOrAuthorityCannotReuseProof()
    {
        var purpose = Purpose(); var generation = Generation(purpose);
        var codec = new PeriodTransferSessionProof(new EphemeralDataProtectionProvider());
        var proof = codec.TrySeal(purpose, generation, Now)!;
        foreach (var other in new[] { purpose with { TenantId = Id() }, purpose with { CompanyId = Id() },
            purpose with { BranchId = Id() }, purpose with { Recipient = TransferSessionRecipient.Projects },
            purpose with { Side = TransferSessionSide.New }, purpose with { RequestId = Id() }, purpose with { VoteId = Id() },
            purpose with { AccountId = Id() }, purpose with { MembershipId = Id() }, purpose with { EmployeeId = Id() },
            purpose with { SessionId = Id() }, purpose with { ExactBasisKey = new string('C', 64) },
            purpose with { WorkplaceKey = new string('D', 64) }, purpose with { PermissionRevision = purpose.PermissionRevision + 1 } })
            Assert.Null(codec.TryOpen(proof, other, Now));
        Assert.Null(codec.TrySeal(purpose with { AccountId = Id() }, generation, Now));
        Assert.Null(codec.TrySeal(purpose with { SessionId = Id() }, generation, Now));
        Assert.Null(codec.TrySeal(purpose with { ExactBasisKey = new string('a', 64) }, generation, Now));
    }

    [Fact]
    public void OldGenerationTerminalIsStaleButReplacementLookupOrAbsenceIsIndeterminate()
    {
        var purpose = Purpose(); var generation = Generation(purpose);
        var codec = new PeriodTransferSessionProof(new EphemeralDataProtectionProvider());
        var witness = codec.TryOpen(codec.TrySeal(purpose, generation, Now), purpose, Now)!;
        var ended = Now.AddSeconds(1);
        foreach (var reason in new[] { SessionGenerationEnd.Rotated, SessionGenerationEnd.Revoked })
        {
            var terminal = generation with { EndedAt = ended, End = reason };
            Assert.Equal(TransferSessionValidity.Indeterminate, witness.Evaluate(terminal, Now));
            Assert.Equal(TransferSessionValidity.Stale, witness.Evaluate(terminal, ended));
            Assert.Null(codec.TrySeal(purpose, terminal, ended));
        }
        Assert.Equal(TransferSessionValidity.Indeterminate, witness.Evaluate(generation with { GenerationId = Id() }, ended));
        Assert.Equal(TransferSessionValidity.Indeterminate, witness.Evaluate(null, ended));
        Assert.Equal(TransferSessionValidity.Indeterminate, witness.Evaluate(generation with { EndedAt = ended, End = SessionGenerationEnd.Invalidated }, ended));
        Assert.Equal(TransferSessionValidity.Indeterminate, witness.Evaluate(generation with { EndedAt = Now.AddTicks(-1), End = SessionGenerationEnd.Revoked }, ended));
    }

    [Fact]
    public void PersistedTestKeyringReopensExactProofButFreshOrLostRingCannot()
    {
        var parent = Directory.CreateTempSubdirectory("craftos-transfer-proof-");
        try
        {
            var original = Directory.CreateDirectory(Path.Combine(parent.FullName, "original"));
            var restored = Directory.CreateDirectory(Path.Combine(parent.FullName, "restored"));
            var missing = Directory.CreateDirectory(Path.Combine(parent.FullName, "missing"));
            static IDataProtectionProvider Ring(DirectoryInfo path) => DataProtectionProvider.Create(path,
                b => b.SetApplicationName("CraftOS.Identity.Test"));
            var purpose = Purpose(); var generation = Generation(purpose);
            var codec = new PeriodTransferSessionProof(Ring(original));
            var proof = Assert.IsType<string>(codec.TrySeal(purpose, generation, Now));
            var files = original.GetFiles("*.xml"); Assert.NotEmpty(files);
            foreach (var file in files) file.CopyTo(Path.Combine(restored.FullName, file.Name));
            var reopened = Assert.IsType<TransferSessionWitness>(new PeriodTransferSessionProof(Ring(restored))
                .TryOpen(proof, purpose, Now));
            Assert.Equal(TransferSessionValidity.Current, reopened.Evaluate(generation, Now));
            Assert.Null(new PeriodTransferSessionProof(Ring(missing)).TryOpen(proof, purpose, Now));
        }
        finally { parent.Delete(recursive: true); }
    }

    [Fact]
    public void MissingMalformedFutureClockOrWrongKeyNeverConstitutesStaleEvidence()
    {
        var purpose = Purpose(); var generation = Generation(purpose);
        var keys = new EphemeralDataProtectionProvider();
        var codec = new PeriodTransferSessionProof(keys);
        var proof = codec.TrySeal(purpose, generation, Now)!;
        Assert.Null(codec.TryOpen(proof, purpose, Now.AddTicks(-1)));
        Assert.Null(codec.TryOpen(proof, purpose, DateTime.SpecifyKind(Now, DateTimeKind.Local)));
        Assert.Null(new PeriodTransferSessionProof(new EphemeralDataProtectionProvider()).TryOpen(proof, purpose, Now));
        Assert.Null(codec.TryOpen(proof[..(proof.Length / 2)], purpose, Now));
        Assert.Null(codec.TryOpen(new string('x', 16_385), purpose, Now));
        var wrongPurpose = keys.CreateProtector("CraftOS.Identity.SomeUnrelatedTicket").Protect("anything");
        Assert.Null(codec.TryOpen(wrongPurpose, purpose, Now));
        var malformed = keys.CreateProtector("CraftOS.Identity.PeriodTransferVote.v1").Protect(JsonSerializer.Serialize(new { unexpected = 1 }));
        Assert.Null(codec.TryOpen(malformed, purpose, Now));
        Assert.Null(codec.TrySeal(purpose, null, Now));
        Assert.Null(codec.TrySeal(purpose, generation, generation.ExpiresAt));
        Assert.Null(codec.TrySeal(purpose, generation with { GeneratedAt = Now.AddTicks(1) }, Now));
    }
}
