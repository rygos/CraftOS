using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PeriodTransferVoteProofKeyTests
{
    private static Guid Id() => Guid.NewGuid();
    private static string Digest(char c) => new(c, 64);
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    private const string Witness = "Synthetic-opaque_Witness0";

    private sealed class Fixture
    {
        internal readonly PeriodTransferRequest Request;
        internal readonly TransferVoteWorkplaceHead Head;
        internal readonly PeriodTransferDecision Vote;

        internal Fixture(PeriodRecipient recipient = PeriodRecipient.Payroll, bool predecessor = false)
        {
            var tenant = Id(); var company = Id();
            var oldBranch = Id(); var newBranch = Id();
            var previous = predecessor ? Id() : (Guid?)null;
            var old = new PeriodDelivery(tenant, company, Id(), recipient, oldBranch, Id(), Id(), Id(),
                "2026-11", predecessor ? 5 : 1, previous, Digest('A'));
            var next = old with { PeriodId = Id(), BranchId = newBranch, Version = old.Version + 2,
                PreviousId = old.PeriodId, SourceKey = Digest('B') };
            var series = predecessor ? Id() : old.PeriodId;
            var inbox = predecessor ? new TransferInboxHead(tenant, company, recipient, series, old.Month,
                previous!.Value, 3, Id()) : (TransferInboxHead?)null;
            var applicant = new TransferWorkplace(tenant, company, newBranch, old.ApplicantId,
                old.ApplicantMembershipId, old.EmployeeId, Digest('E'));
            var basis = new PeriodTransferBasis(new(old, series, 1, Digest('C'), Id()),
                new(next, series, 1, Digest('D'), Id()), applicant, inbox);
            Request = new(Id(), basis, Now);
            Head = new(tenant, company, Id(), Id(), oldBranch, Id(), 7, true);
            var workplace = new TransferWorkplace(tenant, company, oldBranch, Id(), Head.MembershipId!.Value,
                Head.EmployeeId, Head.Stamp()!);
            Vote = new(Id(), Request, TransferSide.Original, new(workplace, Id(), 9), TransferVote.Approve,
                Now.AddSeconds(1).AddTicks(7));
        }

        internal TransferVoteProofPurpose? Prepare(PeriodTransferDecision? vote = null,
            TransferVoteWorkplaceHead? head = null, bool unique = true, DateTime? now = null) =>
            PeriodTransferVoteProofKey.Prepare(vote ?? Vote, head ?? Head, unique, now ?? Now.AddSeconds(3));

        internal TransferVoteProofKey Key(string witness = Witness) =>
            Assert.IsType<TransferVoteProofKey>(PeriodTransferVoteProofKey.Bind(Vote, Head, true,
                witness, Now.AddSeconds(3)));

        internal TransferVoteProofPurpose Rebase(PeriodTransferBasis basis) =>
            Assert.IsType<TransferVoteProofPurpose>(Prepare(Vote with { Request = Request with { Basis = basis } }));
    }

    [Fact]
    public void ExactCanonicalPurposeHasNoSessionOrWitnessAndPendingNeverCounts()
    {
        var f = new Fixture();
        var key = f.Key();
        var p = key.Purpose;
        Assert.False(key.CountsForAuthorization);
        Assert.Equal(f.Head.Revision, p.WorkplaceRevision);
        Assert.Equal(f.Head.TeamId, p.TeamId);
        Assert.Equal(f.Vote.DecidedAt.Ticks, p.DecidedAtUtcTicks);
        Assert.Equal(f.Head.Stamp(), p.WorkplaceKey);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(Witness))), key.ProtectedWitnessKey);
        Assert.DoesNotContain(Witness, key.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(f.Vote.Signer.SessionId.ToString("D"), key.ToString(), StringComparison.OrdinalIgnoreCase);
        var stampMaterial = FormattableString.Invariant(
            $"CraftOS workplace v1/{f.Head.TenantId:D}/{f.Head.CompanyId:D}/{f.Head.MembershipId:D}/{f.Head.EmployeeId:D}/{f.Head.BranchId:D}/{f.Head.Revision}");
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stampMaterial))), p.WorkplaceKey);

        // Independent expected bytes: ordered compact JSON of the neutral
        // scalar key. This is not a serialization of the opaque witness.
        var expected = FormattableString.Invariant(
            $"[\"CraftOS.TimeTracking.TransferVotePurpose.v1\",\"{p.TenantId:D}\",\"{p.CompanyId:D}\",\"{p.RequestId:D}\",{(int)p.Recipient},{(int)p.Side},\"{p.VoteId:D}\",{(int)p.Vote},{p.DecidedAtUtcTicks},\"{p.AccountId:D}\",\"{p.MembershipId:D}\",\"{p.EmployeeId:D}\",\"{p.BranchId:D}\",\"{p.TeamId:D}\",{p.WorkplaceRevision},\"{p.WorkplaceKey}\",{p.PermissionRevision},\"{p.BasisKey}\"]");
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(expected))),
            PeriodTransferVoteProofKey.PurposeKey(p));
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            Assert.Equal(key, f.Key());
            Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(expected))),
                PeriodTransferVoteProofKey.PurposeKey(p));
        }
        finally { CultureInfo.CurrentCulture = culture; }
        Assert.NotEqual(key.ProtectedWitnessKey, f.Key(Witness + "1").ProtectedWitnessKey);
        Assert.Equal(key.Purpose, f.Key(Witness + "1").Purpose);
    }

    [Fact]
    public void EachExactPurposeFieldIsBoundAndMalformedPurposeCannotBeHashed()
    {
        var p = new Fixture().Key().Purpose;
        var hash = PeriodTransferVoteProofKey.PurposeKey(p);
        Assert.NotNull(hash);
        foreach (var other in new[]
        {
            p with { TenantId = Id() }, p with { CompanyId = Id() }, p with { RequestId = Id() },
            p with { Recipient = PeriodRecipient.Projects }, p with { Side = TransferSide.New },
            p with { VoteId = Id() }, p with { Vote = TransferVote.Reject },
            p with { DecidedAtUtcTicks = p.DecidedAtUtcTicks + 1 },
            p with { AccountId = Id() }, p with { MembershipId = Id() }, p with { EmployeeId = Id() },
            p with { BranchId = Id() }, p with { TeamId = null }, p with { TeamId = Id() },
            p with { WorkplaceRevision = p.WorkplaceRevision + 1 }, p with { WorkplaceKey = Digest('F') },
            p with { PermissionRevision = p.PermissionRevision + 1 }, p with { BasisKey = Digest('F') }
        })
        {
            Assert.NotNull(PeriodTransferVoteProofKey.PurposeKey(other));
            Assert.NotEqual(hash, PeriodTransferVoteProofKey.PurposeKey(other));
        }
        foreach (var invalid in new[]
        {
            p with { TenantId = Guid.Empty }, p with { VoteId = p.RequestId }, p with { TeamId = Guid.Empty },
            p with { Recipient = (PeriodRecipient)0 }, p with { Side = (TransferSide)99 },
            p with { Vote = (TransferVote)0 }, p with { DecidedAtUtcTicks = -1 },
            p with { WorkplaceRevision = 0 }, p with { PermissionRevision = 0 },
            p with { WorkplaceKey = "invalid" }, p with { BasisKey = new string('a',64) }
        })
            Assert.Null(PeriodTransferVoteProofKey.PurposeKey(invalid));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BasisBindsBothExactPinsAndOptionalPredecessor(bool predecessor)
    {
        var f = new Fixture(predecessor: predecessor);
        var p = f.Key().Purpose;
        var b = f.Request.Basis;
        var old = b.Original; var next = b.Successor;
        var changed = new[]
        {
            b with { Original = old with { PayloadKey = Digest('F') } },
            b with { Successor = next with { PayloadKey = Digest('F') } },
            b with { Original = old with { Delivery = old.Delivery with { SourceKey = Digest('F') } } },
            b with { Successor = next with { Delivery = next.Delivery with { SourceKey = Digest('F') } } },
            b with { Original = old with { ApprovalRequestId = Id() } },
            b with { Successor = next with { ApprovalRequestId = Id() } },
            b with { Successor = next with { Delivery = next.Delivery with { Version = next.Delivery.Version + 1 } } },
            b with { CurrentApplicant = b.CurrentApplicant with { WorkplaceStamp = Digest('F') } }
        };
        foreach (var basis in changed)
            Assert.NotEqual(p.BasisKey, f.Rebase(basis).BasisKey);
        var changedMonth = b with
        {
            Original = old with { Delivery = old.Delivery with { Month = "2026-10" } },
            Successor = next with { Delivery = next.Delivery with { Month = "2026-10" } },
            Head = b.Head is { } priorMonth ? priorMonth with { Month = "2026-10" } : null
        };
        Assert.NotEqual(p.BasisKey, f.Rebase(changedMonth).BasisKey);
        var changedTarget = b with
        {
            Original = old with { Delivery = old.Delivery with { Recipient = PeriodRecipient.Projects } },
            Successor = next with { Delivery = next.Delivery with { Recipient = PeriodRecipient.Projects } },
            Head = b.Head is { } priorTarget ? priorTarget with { Recipient = PeriodRecipient.Projects } : null
        };
        Assert.NotEqual(p.BasisKey, f.Rebase(changedTarget).BasisKey);
        if (b.Head is { } head)
        {
            Assert.NotEqual(p.BasisKey, f.Rebase(b with { Head = head with { ReceiptId = Id() } }).BasisKey);
            Assert.NotEqual(p.BasisKey, f.Rebase(b with { Head = head with { Version = 4 } }).BasisKey);
        }
        var newRequest = f.Request with { Id = Id(), RequestedAt = f.Request.RequestedAt.AddTicks(1) };
        Assert.NotEqual(p.BasisKey,
            Assert.IsType<TransferVoteProofPurpose>(f.Prepare(f.Vote with { Request = newRequest })).BasisKey);
        Assert.Null(f.Prepare(f.Vote with { Request = f.Request with { Basis = b with
            { Successor = next with { Delivery = next.Delivery with { PreviousId = Id() } } } } }));
    }

    [Fact]
    public void MintingRequiresExactCurrentUniqueHeadAndValidActualDecision()
    {
        var f = new Fixture();
        Assert.Null(f.Prepare(unique: false));
        Assert.Null(PeriodTransferVoteProofKey.Prepare(f.Vote, null, true, Now.AddSeconds(3)));
        foreach (var h in new[]
        {
            f.Head with { Active = false }, f.Head with { MembershipId = null },
            f.Head with { BranchId = Guid.Empty }, f.Head with { TeamId = Guid.Empty },
            f.Head with { EmployeeId = Id() }, f.Head with { CompanyId = Id() },
            f.Head with { MembershipId = Id() }, f.Head with { Revision = f.Head.Revision + 1 },
            f.Head with { Revision = f.Head.Revision - 1 }
        })
            Assert.Null(f.Prepare(head: h));
        Assert.Null(f.Prepare(f.Vote with { Side = TransferSide.New }));
        Assert.Null(f.Prepare(f.Vote with { Id = f.Request.Id }));
        Assert.Null(f.Prepare(f.Vote with { DecidedAt = Now.AddTicks(-1) }));
        Assert.Null(f.Prepare(now: Now));
        Assert.Null(f.Prepare(now: DateTime.SpecifyKind(Now.AddSeconds(3), DateTimeKind.Unspecified)));
        Assert.Null(f.Prepare(f.Vote with { Signer = f.Vote.Signer with { Workplace =
            f.Request.Basis.CurrentApplicant } }));
        foreach (var invalid in new string?[] { null, "", "space x", "ä", new string('A',16_385) })
            Assert.Null(PeriodTransferVoteProofKey.Bind(f.Vote, f.Head, true, invalid, Now.AddSeconds(3)));
    }

    [Fact]
    public void NeutralHeadComparisonNeverTurnsAbsenceRollbackOrContradictionIntoChanged()
    {
        var f = new Fixture();
        var pending = f.Key();
        var p = pending.Purpose;
        Assert.Equal(TransferWorkplaceComparison.Exact,
            PeriodTransferVoteProofKey.CompareAuthoritativeHead(p, f.Head, true));
        Assert.Equal(TransferWorkplaceComparison.Indeterminate,
            PeriodTransferVoteProofKey.CompareAuthoritativeHead(p, null, true));
        Assert.Equal(TransferWorkplaceComparison.Indeterminate,
            PeriodTransferVoteProofKey.CompareAuthoritativeHead(p, f.Head with { Revision = 8 }, false));
        foreach (var contradictory in new[]
        {
            f.Head with { Revision = 6 }, f.Head with { TeamId = null },
            f.Head with { BranchId = Id() }, f.Head with { MembershipId = null },
            f.Head with { Active = false }, f.Head with { Revision = 8, EmployeeId = Id() },
            f.Head with { Revision = 8, CompanyId = Id() }, f.Head with { Revision = 8, TeamId = Guid.Empty }
        })
            Assert.Equal(TransferWorkplaceComparison.Indeterminate,
                PeriodTransferVoteProofKey.CompareAuthoritativeHead(p, contradictory, true));
        var changed = f.Head with { Revision = 8, Active = false, MembershipId = null, BranchId = null, TeamId = null };
        Assert.Equal(TransferWorkplaceComparison.Changed,
            PeriodTransferVoteProofKey.CompareAuthoritativeHead(p, changed, true));
        Assert.Equal(TransferWorkplaceComparison.Indeterminate,
            PeriodTransferVoteProofKey.CompareAuthoritativeHead(p with { VoteId = Guid.Empty }, changed, true));
        // Even proved neutral change is not a verified historical session
        // proof or a restart authority. The type stays a pending vote key.
        Assert.False(pending.CountsForAuthorization);
    }
}
