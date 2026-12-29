using CraftOS.Identity;
using Xunit;
using static CraftOS.Identity.FirstAdminClaim;

namespace CraftOS.Host.Tests;

public sealed class FirstAdminClaimTests
{
    private static readonly DateTime Start = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Now = Start.AddMinutes(2);
    private static readonly Guid Other = new("00000000-0000-4000-8000-000000000004");
    private static readonly Binding Exact = new(Origin.ProvenNewEmpty,
        new("00000000-0000-4000-8000-000000000001"), new("00000000-0000-4000-8000-000000000002"),
        new("00000000-0000-4000-8000-000000000003"), new string('A', 64), new string('C', 64),
        new string('D', 64), Start, Start.AddMinutes(15));

    private static readonly Freshness Expected = new(new("00000000-0000-4000-8000-000000000001"), new string('A', 64));

    private static readonly OperatorIntent Intent = new(new("00000000-0000-4000-8000-000000000002"),
        new("00000000-0000-4000-8000-000000000003"), new string('C', 64), new string('D', 64), Start, Start.AddMinutes(15));

    private static LatestInstallation EmptyAt(DateTime time) => new(InstallationStatus.NewEmpty, Exact, time);
    private static LatestInstallation LiveAt(DateTime time) => new(InstallationStatus.Pending, Exact, time);
    private static FirstAdminClaim Fresh() => Assert.IsType<FirstAdminClaim>(FromNewInstallation(Expected, Intent, Exact));
    private static FirstAdminClaim Pending() => Fresh().Evaluate(Command.Reserve, EmptyAt(Now), Now).Next;
    private static DateTime Unspecified(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

    private static Binding[] Invalid() =>
    [
        Exact with { Source = Origin.Unknown }, Exact with { Source = Origin.Legacy },
        Exact with { Source = Origin.Restored }, Exact with { Source = Origin.Partial },
        Exact with { Source = (Origin)99 }, Exact with { InstallationId = Guid.Empty },
        Exact with { InstallationId = new("00000000-0000-1000-8000-000000000001") },
        Exact with { InstallationId = new("00000000-0000-4000-c000-000000000001") },
        Exact with { ClaimId = new("00000000-0000-1000-8000-000000000002") },
        Exact with { TargetId = new("00000000-0000-4000-c000-000000000003") },
        Exact with { ActivationDigest = null! }, Exact with { ActivationDigest = new string('0', 64) },
        Exact with { ActivationDigest = new string('d', 64) }, Exact with { ActivationDigest = Exact.FreshnessDigest },
        Exact with { TargetIdentityDigest = null! }, Exact with { TargetIdentityDigest = new string('0', 64) },
        Exact with { TargetIdentityDigest = Exact.ActivationDigest }, Exact with { TargetIdentityDigest = Exact.FreshnessDigest },
        Exact with { ClaimId = Guid.Empty }, Exact with { TargetId = Guid.Empty },
        Exact with { FreshnessDigest = null! }, Exact with { FreshnessDigest = new string('0', 64) },
        Exact with { FreshnessDigest = new string('A', 63) }, Exact with { FreshnessDigest = new string('a', 64) },
        Exact with { FreshnessDigest = new string('Z', 64) }, Exact with { ActivatedAt = Unspecified(Start) },
        Exact with { ExpiresAt = Unspecified(Exact.ExpiresAt) }, Exact with { ExpiresAt = Start },
        Exact with { ExpiresAt = Exact.ExpiresAt.AddTicks(1) }
    ];

    private static Binding[] Changed() =>
    [
        null!, .. Invalid(), Exact with { InstallationId = Other }, Exact with { ClaimId = Other },
        Exact with { TargetId = Other }, Exact with { FreshnessDigest = new string('B', 64) },
        Exact with { TargetIdentityDigest = new string('F', 64) }, Exact with { ActivationDigest = new string('B', 64) },
        Exact with { ActivatedAt = Start.AddTicks(1) }, Exact with { ExpiresAt = Exact.ExpiresAt.AddTicks(-1) }
    ];

    [Fact]
    public void OnlyExplicitCompleteNewInstallationCanStart()
    {
        Assert.Null(FromNewInstallation(null, Intent, Exact));
        Assert.Null(FromNewInstallation(Expected, null, Exact));
        Assert.Null(FromNewInstallation(Expected with { InstallationId = Other }, Intent, Exact));
        Assert.Null(FromNewInstallation(Expected with { Digest = new string('B', 64) }, Intent, Exact));
        Assert.Null(FromNewInstallation(Expected, Intent with { ActivatedAt = Unspecified(Start) }, Exact));
        foreach (var invalid in Invalid())
            Assert.False(invalid.Valid);
        foreach (var other in Changed())
            Assert.Null(FromNewInstallation(Expected, Intent, other));

        var fresh = Fresh();
        Assert.Equal(Phase.Fresh, fresh.State);
        Assert.Equal(Proposal.OperatorReserve, fresh.Evaluate(Command.Reserve, EmptyAt(Start), Start).Decision);
        Assert.Equal(Proposal.Denied, fresh.Evaluate(Command.Resume, LiveAt(Now), Now, new(Exact, Now)).Decision);
        Assert.Equal(Proposal.Denied, fresh.Evaluate(Command.FinalizeClaim, LiveAt(Now), Now,
            new(Exact, Now), new(Exact, Now), new(Exact, Now)).Decision);
    }

    [Fact]
    public void CopiedOriginalCannotReplaceIndependentCurrentInstallationStatus()
    {
        var pending = Pending();
        foreach (var status in Enum.GetValues<InstallationStatus>().Append((InstallationStatus)99))
        {
            var latest = new LatestInstallation(status, Exact with { }, Now);
            if (status != InstallationStatus.NewEmpty)
                Assert.Equal(Proposal.Denied, Fresh().Evaluate(Command.Reserve, latest, Now).Decision);
            if (status != InstallationStatus.Pending)
                AssertCannotContinue(pending, latest, new(Exact, Now));
        }
        Assert.Equal(Proposal.Denied, Fresh().Evaluate(Command.Reserve, null, Now).Decision);
        AssertCannotContinue(pending, null, new(Exact, Now));
        foreach (var time in new[] { Now.AddTicks(-1), Now.AddTicks(1), Unspecified(Now) })
        {
            Assert.Equal(Proposal.Denied, Fresh().Evaluate(Command.Reserve, EmptyAt(time), Now).Decision);
            AssertCannotContinue(pending, LiveAt(time), new(Exact, Now));
        }
    }

    private static void AssertCannotContinue(FirstAdminClaim pending, LatestInstallation? latest, VerifiedActivation? proof)
    {
        Assert.Equal(Proposal.Denied, pending.Evaluate(Command.Resume, latest, Now, proof).Decision);
        var (next, decision) = pending.Evaluate(Command.FinalizeClaim, latest, Now, proof, new(Exact, Now), new(Exact, Now));
        Assert.Equal(Proposal.Denied, decision);
        Assert.Equal(Phase.Pending, next.State);
        Assert.Same(Exact, next.Original);
    }

    [Fact]
    public void RecheckAndEachAssessmentMustIndependentlyMatchTheOriginal()
    {
        var pending = Pending();
        foreach (var other in Changed())
        {
            Assert.Equal(Proposal.Denied, Fresh().Evaluate(Command.Reserve, EmptyAt(Now) with { For = other }, Now).Decision);
            AssertCannotContinue(pending, LiveAt(Now) with { For = other }, new(Exact, Now));
            AssertCannotContinue(pending, LiveAt(Now), new(other, Now));
            Assert.Equal(Proposal.Denied, pending.Evaluate(Command.FinalizeClaim, LiveAt(Now), Now,
                new(Exact, Now), new(other, Now), new(Exact, Now)).Decision);
            Assert.Equal(Proposal.Denied, pending.Evaluate(Command.FinalizeClaim, LiveAt(Now), Now,
                new(Exact, Now), new(Exact, Now), new(other, Now)).Decision);
        }
    }

    [Fact]
    public void OnlyExactResumeCanContinuePendingWithoutRenewal()
    {
        var fresh = Fresh();
        var (pending, reserve) = fresh.Evaluate(Command.Reserve, EmptyAt(Now), Now);
        Assert.Equal(Proposal.OperatorReserve, reserve);
        Assert.Equal(Phase.Pending, pending.State);
        Assert.Equal(Phase.Fresh, fresh.State);
        Assert.Equal(Proposal.Denied, pending.Evaluate(Command.Reserve, EmptyAt(Now), Now).Decision);
        Assert.Equal(Proposal.Denied, pending.Evaluate(Command.Reserve,
            EmptyAt(Now) with { For = Exact with { ClaimId = Other } }, Now).Decision);
        Assert.Equal(Proposal.Denied, pending.Evaluate((Command)99, LiveAt(Now), Now, new(Exact, Now)).Decision);
        var later = Now.AddMinutes(1);
        var (resumed, resume) = pending.Evaluate(Command.Resume, LiveAt(later), later, new(Exact with { }, later));
        Assert.Equal(Proposal.OperatorResume, resume);
        Assert.Equal(Phase.Pending, resumed.State);
        Assert.Same(Exact, resumed.Original);
        Assert.Equal(Proposal.Denied, resumed.Evaluate(Command.Resume, LiveAt(Now), Now, new(Exact, Now)).Decision);
        Assert.Equal(Proposal.Denied, resumed.Evaluate(Command.FinalizeClaim, LiveAt(later), later,
            new(Exact, later), new(Exact, Now), new(Exact, Now)).Decision);
        Assert.Equal(Proposal.Denied, resumed.Evaluate(Command.Resume, LiveAt(later), later, new(Exact, Now)).Decision);
    }

    [Fact]
    public void MissingStaleFutureAndNonUtcAssessmentsFailClosed()
    {
        var pending = Pending();
        var latest = LiveAt(Now);
        AssertCannotContinue(pending, latest, null);
        Assert.Equal(Proposal.Denied, pending.Evaluate(Command.FinalizeClaim, latest, Now, new(Exact, Now)).Decision);
        Assert.Equal(Proposal.Denied, pending.Evaluate(Command.FinalizeClaim, latest, Now,
            new(Exact, Now), new(Exact, Now)).Decision);
        Assert.Equal(Proposal.Denied, pending.Evaluate(Command.FinalizeClaim, latest, Now,
            new(Exact, Now), null, new(Exact, Now)).Decision);
        foreach (var time in new[] { Now.AddTicks(-1), Now.AddTicks(1), Unspecified(Now) })
        {
            AssertCannotContinue(pending, latest, new(Exact, time));
            Assert.Equal(Proposal.Denied, pending.Evaluate(Command.FinalizeClaim, latest, Now,
                new(Exact, Now), new(Exact, time), new(Exact, Now)).Decision);
            Assert.Equal(Proposal.Denied, pending.Evaluate(Command.FinalizeClaim, latest, Now,
                new(Exact, Now), new(Exact, Now), new(Exact, time)).Decision);
        }
    }

    [Fact]
    public void UtcAndMonotonicTimeAreRequiredEvenAfterDenial()
    {
        Assert.Equal(Proposal.Denied, Fresh().Evaluate(Command.Reserve, EmptyAt(Start.AddTicks(-1)), Start.AddTicks(-1)).Decision);
        foreach (var time in new[] { Unspecified(Now), DateTime.SpecifyKind(Now, DateTimeKind.Local) })
            Assert.Equal(Proposal.Denied, Fresh().Evaluate(Command.Reserve, EmptyAt(Now), time).Decision);
        var later = Pending().Evaluate(Command.Resume, null, Now.AddTicks(1)).Next;
        Assert.Equal(Proposal.Denied, later.Evaluate(Command.FinalizeClaim, LiveAt(Now), Now,
            new(Exact, Now), new(Exact, Now), new(Exact, Now)).Decision);
    }

    [Fact]
    public void AbsoluteDeadlineLocksFreshAndResumedEvenOnMismatchAndSubsequentRollback()
    {
        var end = Exact.ExpiresAt;
        var last = end.AddTicks(-1);
        var resumed = Pending().Evaluate(Command.Resume, LiveAt(last), last, new(Exact, last)).Next;
        Assert.Equal(Phase.Expired, Fresh().Evaluate(Command.Reserve, EmptyAt(end), end).Next.State);
        var shorter = Exact with { ExpiresAt = Now };
        var shortClaim = FromNewInstallation(Expected, Intent with { ExpiresAt = Now }, shorter)!;
        Assert.Equal(Phase.Expired, shortClaim.Evaluate(Command.Reserve, EmptyAt(Now) with { For = shorter }, Now).Next.State);
        Assert.Equal(Phase.Expired, resumed.Evaluate(Command.Resume, null, end).Next.State);
        var (expired, decision) = resumed.Evaluate(Command.FinalizeClaim, LiveAt(end), end,
            new(Exact, last), new(Exact, last), new(Exact, last));
        Assert.Equal(Proposal.Denied, decision);
        Assert.Equal(Phase.Expired, expired.State);
        AssertTerminal(expired);
    }

    [Fact]
    public void BothAssessmentsBeforeDeadlineProposeIrreversibleConsumptionOnly()
    {
        var last = Exact.ExpiresAt.AddTicks(-1);
        var (consumed, decision) = Pending().Evaluate(Command.FinalizeClaim, LiveAt(last), last,
            new(Exact, last), new(Exact, last.AddTicks(-1)), new(Exact, last));
        Assert.Equal(Proposal.OperatorConsume, decision);
        Assert.Equal(Phase.Consumed, consumed.State);
        AssertTerminal(consumed);
    }

    private static void AssertTerminal(FirstAdminClaim terminal)
    {
        foreach (var time in new[] { Now, terminal.ObservedAt, Exact.ExpiresAt.AddTicks(1) })
        foreach (var binding in new[] { Exact, Exact with { ClaimId = Other } })
        foreach (var result in new[]
        {
            terminal.Evaluate(Command.Reserve, EmptyAt(time) with { For = binding }, time),
            terminal.Evaluate(Command.Resume, LiveAt(time) with { For = binding }, time, new(binding, time)),
            terminal.Evaluate(Command.FinalizeClaim, LiveAt(time) with { For = binding }, time,
                new(binding, time), new(binding, time), new(binding, time))
        })
        {
            Assert.Equal(Proposal.Denied, result.Decision);
            Assert.Same(terminal, result.Next);
        }
    }
}
