using Xunit;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;
using Registry = CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.Host.Tests;

public sealed class FeedbackProcessValidityV1Tests
{
    private static readonly DateTimeOffset Issued = new(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Utc = Issued;
        internal long Stamp;
        internal bool Unavailable;
        internal bool FrequencyUnavailable;
        internal long Frequency = TimeSpan.TicksPerSecond;
        public override long TimestampFrequency => FrequencyUnavailable ? throw new InvalidOperationException() : Frequency;
        public override DateTimeOffset GetUtcNow() => Unavailable ? throw new InvalidOperationException() : Utc;
        public override long GetTimestamp() => Stamp;
        internal void Advance(TimeSpan span)
        {
            Utc += span;
            Stamp += span.Ticks;
        }
    }

    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static Release Case(int n = 1) => new(Id(n), Id(2), Id(3), Id(4), Id(5));
    private static Binding Invite(int id = 6) => new(Case(), Id(id), Id(7), Id(8), Issued, Issued + Lifetime);
    private static byte[] Bytes(byte value) => Enumerable.Repeat(value, DigestBytes).ToArray();

    private static bool Admit(Registry registry, Binding binding, byte[] digest, bool confirmed)
    {
        if (!confirmed) return registry.ReserveFresh(binding, digest, false) is not null;
        var reservation = registry.ReserveFresh(binding, digest, true);
        return reservation is not null && registry.ConfirmCommittedFresh(reservation, binding, digest, true);
    }

    private static bool Consume(Registry registry, Binding binding, Clock clock, byte digest = 1,
        int request = 9, byte fingerprint = 2, Disposition outcome = Disposition.Stars, bool pending = true) =>
        registry.TryRetireForCommit(binding, Bytes(digest), Id(request), Bytes(fingerprint), outcome, clock.Utc, pending);

    private static bool Repeat(Registry registry, Binding binding, DateTimeOffset recorded,
        byte digest = 1, int request = 9, byte fingerprint = 2, Disposition outcome = Disposition.Stars,
        bool currentReceipt = true) =>
        registry.CanRepeat(binding, Bytes(digest), Id(request), Bytes(fingerprint), outcome,
            Id(9), Bytes(2), Disposition.Stars, recorded, currentReceipt);

    [Fact]
    public void FreshInstanceCannotReadmitOrUseHistoricalDurableRow()
    {
        var clock = new Clock();
        var binding = Invite();
        var old = new Registry(clock);
        Assert.True(Admit(old, binding, Bytes(1), true));
        Assert.True(Consume(old, binding, clock));
        Assert.True(Repeat(old, binding, clock.Utc));
        var restarted = new Registry(clock);
        Assert.False(Admit(restarted, binding, Bytes(1), false));
        Assert.False(Consume(restarted, binding, clock));
        Assert.False(Repeat(restarted, binding, clock.Utc));
        Assert.False(restarted.RetireForRevocation(binding, Bytes(1), true));
        Assert.True(Admit(restarted, Invite(10), Bytes(3), true));
        Assert.False(Consume(restarted, binding, clock));
        Assert.True(Consume(restarted, Invite(10), clock, digest: 3));
    }

    [Fact]
    public void ExactPrivateBindingAndAllCurrentObservationsAreRequired()
    {
        var clock = new Clock();
        var item = Invite();
        var registry = new Registry(clock);
        Assert.False(Admit(registry, item, Bytes(1), false));
        Assert.False(Admit(registry, item, new byte[31], true));
        Assert.False(Admit(registry, item with { InvitationId = Guid.Empty }, Bytes(1), true));
        Assert.False(Admit(registry, item with { ExpiresAtUtc = item.ExpiresAtUtc.AddTicks(1) }, Bytes(1), true));
        Assert.False(Admit(registry, item with { IssuedAtUtc = Issued.ToOffset(TimeSpan.FromHours(1)) }, Bytes(1), true));
        Assert.True(Admit(registry, item, Bytes(1), true));
        foreach (var other in new[]
        {
            item with { ReleaseScope = Case(50) },
            item with { ReleaseScope = Case() with { GrantId = Id(50) } },
            item with { ReleaseScope = Case() with { CompanyId = Id(50) } },
            item with { ReleaseScope = Case() with { CustomerId = Id(50) } },
            item with { ReleaseScope = Case() with { OrderId = Id(50) } },
            item with { InvitationId = Id(50) },
            item with { IssuerId = Id(50) },
            item with { IssuerMembershipId = Id(50) },
            item with { IssuedAtUtc = Issued.AddTicks(-1), ExpiresAtUtc = item.ExpiresAtUtc.AddTicks(-1) }
        })
            Assert.False(Consume(registry, other, clock));
        Assert.False(Consume(registry, item, clock, digest: 4));
        Assert.False(Consume(registry, item, clock, pending: false));
        Assert.False(Consume(registry, item, clock, request: 0));
        Assert.False(Consume(registry, item, clock, outcome: (Disposition)0));
        Assert.True(Consume(registry, item, clock));
    }

    [Fact]
    public void UnknownCommitCannotReopenAndOnlyExactCurrentReceiptCanRepeat()
    {
        var clock = new Clock();
        var item = Invite();
        var registry = new Registry(clock);
        Assert.True(Admit(registry, item, Bytes(1), true));
        Assert.True(Consume(registry, item, clock));
        // Simulate an uncertain operation and an older DB snapshot which still
        // reports pending. Neither new use nor a missing receipt is accepted.
        Assert.False(Consume(registry, item, clock));
        Assert.False(Repeat(registry, item, Issued, currentReceipt: false));
        Assert.False(Repeat(registry, item, Issued, request: 10));
        Assert.False(Repeat(registry, item, Issued, fingerprint: 3));
        Assert.False(Repeat(registry, item, Issued, outcome: Disposition.Skip));
        Assert.False(Repeat(registry, item, Issued.AddTicks(1)));
        Assert.False(registry.CanRepeat(item, Bytes(1), Id(9), Bytes(2), Disposition.Stars,
            Id(9), Bytes(3), Disposition.Stars, Issued, true));
        Assert.True(Repeat(registry, item, Issued));
        Assert.False(Consume(registry, item, clock));
        Assert.True(registry.RetireForRevocation(item, Bytes(1), true));
        Assert.False(Repeat(registry, item, Issued));
        Assert.False(Admit(registry, item, Bytes(1), true));
    }

    [Fact]
    public void DeliberateSkipCanOnlyRepeatTheSameSkip()
    {
        var clock = new Clock();
        var item = Invite();
        var registry = new Registry(clock);
        Assert.True(Admit(registry, item, Bytes(1), true));
        Assert.True(Consume(registry, item, clock, outcome: Disposition.Skip));
        Assert.False(Consume(registry, item, clock));
        Assert.False(Repeat(registry, item, Issued));
        Assert.True(registry.CanRepeat(item, Bytes(1), Id(9), Bytes(2), Disposition.Skip,
            Id(9), Bytes(2), Disposition.Skip, Issued, true));
        Assert.False(registry.CanRepeat(item, Bytes(1), Id(9), Bytes(2), Disposition.Skip,
            Id(9), Bytes(2), Disposition.Stars, Issued, true));
    }

    [Fact]
    public void BothHalfOpenClockLimitsAndBackwardsObservationsSealPermanently()
    {
        var item = Invite();
        var clock = new Clock();
        var registry = new Registry(clock);
        Assert.True(Admit(registry, item, Bytes(1), true));
        clock.Advance(Lifetime - TimeSpan.FromTicks(1));
        Assert.True(Consume(registry, item, clock));
        Assert.True(Repeat(registry, item, clock.Utc));
        var recorded = clock.Utc;
        clock.Advance(TimeSpan.FromTicks(1));
        Assert.False(Repeat(registry, item, recorded));
        clock.Utc = Issued;
        Assert.False(Repeat(registry, item, recorded));

        clock = new Clock();
        registry = new Registry(clock);
        Assert.True(Admit(registry, item, Bytes(1), true));
        clock.Stamp = Lifetime.Ticks;
        Assert.False(Consume(registry, item, clock));
        clock.Stamp = 0;
        Assert.False(Consume(registry, item, clock));

        clock = new Clock();
        registry = new Registry(clock);
        Assert.True(Admit(registry, item, Bytes(1), true));
        clock.Utc = Issued + Lifetime;
        Assert.False(Consume(registry, item, clock));
        clock.Utc = Issued;
        Assert.False(Consume(registry, item, clock));

        clock = new Clock();
        registry = new Registry(clock);
        Assert.True(Admit(registry, item, Bytes(1), true));
        clock.Utc = Issued.AddTicks(-1);
        Assert.False(Consume(registry, item, clock));
        clock.Utc = Issued;
        Assert.False(Consume(registry, item, clock));

        clock = new Clock();
        registry = new Registry(clock);
        Assert.True(Admit(registry, item, Bytes(1), true));
        clock.Stamp = -1;
        Assert.False(Consume(registry, item, clock));
        clock.Stamp = 0;
        Assert.False(Consume(registry, item, clock));
    }

    [Fact]
    public void DelayedRegistrationAndClockFailureNeverExtendValidity()
    {
        var clock = new Clock();
        var item = Invite();
        clock.Advance(TimeSpan.FromDays(2));
        var registry = new Registry(clock);
        Assert.True(Admit(registry, item, Bytes(1), true));
        clock.Stamp += TimeSpan.FromDays(5).Ticks;
        Assert.False(Consume(registry, item, clock));
        var other = Invite(11) with { ReleaseScope = Case(21) };
        Assert.True(Admit(registry, other, Bytes(4), true));
        clock.Unavailable = true;
        Assert.False(Consume(registry, other, clock));
        clock.Unavailable = false;
        Assert.False(Consume(registry, other, clock));
    }

    [Fact]
    public void CapacityAndDigestTombstonesDoNotEvictEarlierAdmissions()
    {
        var clock = new Clock();
        var registry = new Registry(clock, 2);
        var item = Invite();
        var other = Invite(11) with { ReleaseScope = Case(21) };
        var third = Invite(12) with { ReleaseScope = Case(22) };
        Assert.True(Admit(registry, item, Bytes(1), true));
        Assert.False(Admit(registry, Invite(13), Bytes(3), true));
        Assert.False(Admit(registry, Invite(13) with { ReleaseScope = Case() with { CompanyId = Id(80) } }, Bytes(3), true));
        Assert.False(Admit(registry, other, Bytes(1), true));
        Assert.True(registry.RetireForRevocation(item, Bytes(1), true));
        Assert.False(Admit(registry, other, Bytes(1), true));
        Assert.True(Admit(registry, other, Bytes(2), true));
        Assert.False(Admit(registry, third, Bytes(3), true));
        Assert.False(Consume(registry, item, clock));
        Assert.True(Consume(registry, other, clock, digest: 2));
        Assert.False(Admit(registry, third, Bytes(3), true));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Registry(clock, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Registry(clock, MaximumEntries + 1));
    }

    [Fact]
    public void ReleaseRetirementCannotTouchAnotherScope()
    {
        var clock = new Clock();
        var registry = new Registry(clock);
        var item = Invite();
        var other = Invite(11) with { ReleaseScope = Case(21) };
        Assert.True(Admit(registry, item, Bytes(1), true));
        Assert.True(Admit(registry, other, Bytes(2), true));
        registry.RetireRelease(Case(), false);
        Assert.False(registry.RetireForRevocation(item, Bytes(3), true));
        registry.RetireRelease(Case(), true);
        Assert.False(Consume(registry, item, clock));
        Assert.True(Consume(registry, other, clock, digest: 2));
        Assert.False(Admit(registry, Invite(13), Bytes(3), true));
        Assert.False(Consume(registry, item, clock));
    }

    [Fact]
    public void ConcurrentFirstUseRetiresAtMostOnceAndRevocationIsTerminal()
    {
        var clock = new Clock();
        var item = Invite();
        var registry = new Registry(clock);
        Assert.True(Admit(registry, item, Bytes(1), true));
        var wins = 0;
        Parallel.For(0, 24, i =>
        {
            if (Consume(registry, item, clock, request: 100 + i))
                Interlocked.Increment(ref wins);
        });
        Assert.Equal(1, wins);
        Assert.True(registry.RetireForRevocation(item, Bytes(1), true));
        Assert.False(Consume(registry, item, clock));

        registry = new Registry(clock);
        Assert.True(Admit(registry, item, Bytes(1), true));
        Parallel.Invoke(() => { _ = Consume(registry, item, clock); },
            () => registry.RetireRelease(Case(), true));
        // If consume won, revocation still makes every later use/repeat deny.
        Assert.False(Consume(registry, item, clock));
        Assert.False(Repeat(registry, item, Issued));
    }

    [Fact]
    public void DefensiveDigestAndFingerprintCopiesAndOpaqueDiagnostics()
    {
        var clock = new Clock();
        var registry = new Registry(clock);
        var item = Invite();
        var digest = Bytes(1);
        Assert.True(Admit(registry, item, digest, true));
        Array.Fill(digest, (byte)99);
        var fingerprint = Bytes(2);
        Assert.True(registry.TryRetireForCommit(item, Bytes(1), Id(9), fingerprint,
            Disposition.Stars, clock.Utc, true));
        Array.Fill(fingerprint, (byte)99);
        Assert.True(Repeat(registry, item, Issued));
        Assert.Equal(nameof(Binding), item.ToString());
        Assert.Equal(nameof(Release), item.ReleaseScope!.ToString());
    }

    [Fact]
    public void ReservationDoesNotAdmitBeforeCommitAndUnknownCommitBurnsEverything()
    {
        var clock = new Clock();
        var item = Invite();
        var registry = new Registry(clock, 3);
        var digest = Bytes(1);
        var reservation = Assert.IsType<Reservation>(registry.ReserveFresh(item, digest, true));
        Array.Fill(digest, (byte)99);
        Assert.Null(registry.ReserveFresh(item, Bytes(1), true));
        Assert.Null(registry.ReserveFresh(Invite(13), Bytes(3), true));
        Assert.False(Consume(registry, item, clock));
        Assert.False(Repeat(registry, item, Issued));
        Assert.False(registry.ConfirmCommittedFresh(reservation, item with { IssuerId = Id(80) }, Bytes(1), true));
        Assert.False(registry.ConfirmCommittedFresh(reservation, item, Bytes(99), true));
        // Rejected or uncertain commit, exactly scoped: no admission and no reuse.
        Assert.False(registry.ConfirmCommittedFresh(reservation, item, Bytes(1), false));
        Assert.False(registry.ConfirmCommittedFresh(reservation, item, Bytes(1), true));
        Assert.Null(registry.ReserveFresh(item, Bytes(3), true));
        Assert.Null(registry.ReserveFresh(Invite(13), Bytes(1), true));
        Assert.False(Consume(registry, item, clock));
        var replacement = Invite(14);
        var next = Assert.IsType<Reservation>(registry.ReserveFresh(replacement, Bytes(4), true));
        Assert.False(registry.ConfirmCommittedFresh(reservation, replacement, Bytes(4), true));
        Assert.True(registry.ConfirmCommittedFresh(next, replacement, Bytes(4), true));
        Assert.False(registry.ConfirmCommittedFresh(next, replacement, Bytes(4), true));
        Assert.True(Consume(registry, replacement, clock, digest: 4));
    }

    [Fact]
    public void ExactReservationHasSingleWinnerForLastSlotBeforeDurableWork()
    {
        var clock = new Clock();
        var registry = new Registry(clock, 1);
        var a = Invite();
        var b = Invite(11) with { ReleaseScope = Case(21) };
        Reservation? ra = null;
        Reservation? rb = null;
        Parallel.Invoke(() => ra = registry.ReserveFresh(a, Bytes(1), true),
            () => rb = registry.ReserveFresh(b, Bytes(2), true));
        Assert.True((ra is null) != (rb is null));
        var winner = ra ?? rb!;
        var chosen = ra is not null ? a : b;
        var digest = ra is not null ? Bytes(1) : Bytes(2);
        Assert.False(registry.ConfirmCommittedFresh(winner, chosen, digest, false));
        Assert.Null(registry.ReserveFresh(a, Bytes(3), true));
        Assert.Null(registry.ReserveFresh(b, Bytes(4), true));
        Assert.False(Consume(registry, a, clock));
        Assert.False(Consume(registry, b, clock, digest: 2));
    }

    [Fact]
    public void ReservationCannotCrossExpiryOrProcessInstance()
    {
        var clock = new Clock();
        var registry = new Registry(clock);
        var item = Invite();
        var reservation = Assert.IsType<Reservation>(registry.ReserveFresh(item, Bytes(1), true));
        var restarted = new Registry(clock);
        Assert.False(restarted.ConfirmCommittedFresh(reservation, item, Bytes(1), true));
        clock.Advance(Lifetime);
        Assert.False(registry.ConfirmCommittedFresh(reservation, item, Bytes(1), true));
        clock.Utc = Issued;
        clock.Stamp = 0;
        Assert.False(registry.ConfirmCommittedFresh(reservation, item, Bytes(1), true));
        Assert.False(Consume(registry, item, clock));
    }

    [Fact]
    public void ParentRevocationBeforeRegistrationNeverPermitsFreshInvitation()
    {
        var clock = new Clock();
        var item = Invite();
        var registry = new Registry(clock);
        registry.RetireRelease(Case(), true);
        Assert.Null(registry.ReserveFresh(item, Bytes(1), true));
        Assert.Null(registry.ReserveFresh(Invite(13), Bytes(3), true));
        Assert.Null(registry.ReserveFresh(Invite(13) with { ReleaseScope = Case() with { CompanyId = Id(80) } }, Bytes(3), true));
        var other = Invite(11) with { ReleaseScope = Case(21) };
        var reservation = Assert.IsType<Reservation>(registry.ReserveFresh(other, Bytes(2), true));
        registry.RetireRelease(other.ReleaseScope, true);
        Assert.False(registry.ConfirmCommittedFresh(reservation, other, Bytes(2), true));
        Assert.Null(registry.ReserveFresh(other with { InvitationId = Id(12) }, Bytes(4), true));
    }

    [Fact]
    public void RetiredReleaseCapacityExhaustionSealsAllOldAndNewUse()
    {
        var clock = new Clock();
        var registry = new Registry(clock, 1);
        var item = Invite();
        Assert.True(Admit(registry, item, Bytes(1), true));
        var otherRelease = Case(21);
        registry.RetireRelease(otherRelease, true);
        registry.RetireRelease(otherRelease, true); // same tombstone is bounded
        Assert.True(Consume(registry, item, clock));
        Assert.True(Repeat(registry, item, Issued));
        registry.RetireRelease(Case(22), true);
        Assert.False(Repeat(registry, item, Issued));
        Assert.Null(registry.ReserveFresh(Invite(12), Bytes(3), true));
    }

    [Fact]
    public void ClockUncertaintyObservedByUnrelatedRegistrationSealsProcess()
    {
        var item = Invite();
        var other = Invite(11) with { ReleaseScope = Case(21) };
        foreach (var mode in Enumerable.Range(0, 5))
        {
            var clock = new Clock();
            var registry = new Registry(clock);
            Assert.True(Admit(registry, item, Bytes(1), true));
            clock.Advance(TimeSpan.FromMinutes(1));
            Assert.True(Consume(registry, item, clock));
            var recorded = clock.Utc;
            switch (mode)
            {
                case 0: clock.Utc = Issued; break;
                case 1: clock.Stamp = 0; break;
                case 2: clock.Unavailable = true; break;
                case 3: clock.Frequency = TimeSpan.TicksPerSecond + 1; break;
                case 4: clock.FrequencyUnavailable = true; break;
            }
            Assert.Null(registry.ReserveFresh(other, Bytes(2), true));
            clock.Utc = recorded.AddMinutes(1);
            clock.Stamp = TimeSpan.FromMinutes(2).Ticks;
            clock.Unavailable = false;
            clock.Frequency = TimeSpan.TicksPerSecond;
            clock.FrequencyUnavailable = false;
            Assert.False(Repeat(registry, item, recorded));
            Assert.Null(registry.ReserveFresh(other, Bytes(2), true));
        }
    }

    [Fact]
    public void ExactMonotonicFractionWithNonTickFrequencyNeverExtendsLifetime()
    {
        var clock = new Clock { Frequency = 3 };
        var registry = new Registry(clock);
        var item = Invite();
        Assert.True(Admit(registry, item, Bytes(1), true));
        // UTC deliberately does not move; monotonic clock still expires.
        clock.Stamp = 168L * 3600 * 3 - 1;
        Assert.True(Consume(registry, item, clock));
        Assert.True(Repeat(registry, item, Issued));
        clock.Stamp++;
        Assert.False(Repeat(registry, item, Issued));
    }


    [Fact]
    public void ClockUnavailableAtConstructionCannotLaterResumeIssuance()
    {
        var clock = new Clock { FrequencyUnavailable = true };
        var registry = new Registry(clock);
        clock.FrequencyUnavailable = false;
        Assert.Null(registry.ReserveFresh(Invite(), Bytes(1), true));
        clock.Frequency = 0;
        registry = new Registry(clock);
        clock.Frequency = TimeSpan.TicksPerSecond;
        Assert.Null(registry.ReserveFresh(Invite(), Bytes(1), true));
    }

}
