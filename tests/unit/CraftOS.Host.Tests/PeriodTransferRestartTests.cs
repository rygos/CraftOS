using System.Collections.Immutable;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PeriodTransferRestartTests
{
    private static Guid Id() => Guid.NewGuid();
    private static string Digest(char c) => new(c, 64);
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private sealed class Fixture
    {
        internal readonly PeriodTransferBasis Basis;
        internal readonly PeriodTransferRequest Prior;
        internal readonly TransferRestartIntent Intent;
        internal readonly TransferSigner Old, New;
        internal readonly PeriodTransferDecision Vote;
        internal readonly TransferRestartState State;

        internal Fixture(PeriodRecipient target = PeriodRecipient.Payroll, bool hasPredecessor = false)
        {
            var tenant = Id(); var company = Id(); var oldBranch = Id(); var newBranch = Id();
            var person = Id(); var account = Id(); var member = Id();
            var previous = hasPredecessor ? Id() : (Guid?)null;
            var original = new PeriodDelivery(tenant, company, Id(), target, oldBranch, person, account, member,
                "2026-11", hasPredecessor ? 5 : 1, previous, Digest('A'));
            var next = original with { PeriodId = Id(), BranchId = newBranch, Version = original.Version + 2,
                PreviousId = original.PeriodId, SourceKey = Digest('B') };
            var series = hasPredecessor ? Id() : original.PeriodId;
            var head = hasPredecessor ? new TransferInboxHead(tenant, company, target, series, original.Month,
                previous!.Value, 3, Id()) : (TransferInboxHead?)null;
            Basis = new(new(original, series, 1, Digest('C'), Id()),
                new(next, series, 1, Digest('D'), Id()),
                new(tenant, company, newBranch, account, member, person, Digest('E')), head);
            Prior = new(Id(), Basis, Now);
            Intent = new(Prior, Id(), Id(), Id(), Id());
            Old = new(new(tenant, company, oldBranch, Id(), Id(), Id(), Digest('F')), Id(), 7);
            New = new(new(tenant, company, newBranch, Id(), Id(), Id(), Digest('1')), Id(), 7);
            var empty = new PeriodTransferJournal(Prior, [], null,
                ImmutableHashSet.Create(Prior.Id, Intent.PriorReservationId), false);
            var vote = PeriodResponsibilityTransfer.Decide(Prior, new(Basis, true, true, true, true, true, true, true, true, true),
                empty, TransferSide.Original, Id(), TransferVote.Approve,
                new(Prior, TransferSide.Original, Old, true, true, true), Now.AddSeconds(1));
            Vote = Assert.IsType<PeriodTransferDecision>(vote.NewlyRecorded);
            State = new(new(Basis, true, true, true, true, true, true, true, true, true),
                empty with { Decisions = [Vote], KnownIds = empty.KnownIds.Add(Vote.Id) },
                new(Intent.PriorReservationId, Prior, false), [new(Vote, TransferVoteEvidence.Stale, TransferVoteEvidence.Current, null)], null);
        }

        internal TransferRestartAccess Access(TransferRestartIntent? intent = null, TransferRestartState? state = null,
            TransferSide side = TransferSide.New) => new(intent ?? Intent, (state ?? State).Current.Basis,
                side, side == TransferSide.Original ? Old with { SessionId = Id() } : New, true, true, true);

        internal TransferRestartResult Restart(TransferRestartState? state = null, TransferRestartAccess? access = null,
            TransferRestartIntent? intent = null, DateTime? now = null) =>
            PeriodTransferRestart.Restart(intent ?? Intent, state ?? State,
                access ?? Access(intent, state), now ?? Now.AddSeconds(3));

        internal TransferRestartState Apply(TransferRestartState before, TransferRestartTransition transition) => before with
        {
            ActiveReservation = transition.Reserve,
            PriorJournal = before.PriorJournal with { KnownIds = transition.NewJournal.KnownIds },
            ExistingRestart = transition.Record
        };
    }

    private static void NoChange(TransferRestartResult result, TransferRestartStatus status)
    {
        Assert.Equal(status, result.Status); Assert.Null(result.Record); Assert.Null(result.NewTransition);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void OneTargetedSideMayRestartExactStaleUnconsumedReservationButTwoFreshVotesAreRequired(int recipient, int side)
    {
        var f = new Fixture((PeriodRecipient)recipient);
        var access = f.Access(side: (TransferSide)side);
        var result = f.Restart(access: access);
        Assert.Equal(TransferRestartStatus.Restarted, result.Status);
        var transition = Assert.IsType<TransferRestartTransition>(result.NewTransition);
        Assert.Equal(f.State.ActiveReservation, transition.Release);
        Assert.Equal(f.Intent.ReplacementReservationId, transition.Reserve.Id);
        Assert.False(transition.Reserve.Consumed);
        Assert.Equal(f.Basis, transition.Record.Replacement.Basis);
        Assert.Equal(f.Intent.ReplacementId, transition.Record.Replacement.Id);
        Assert.Equal(new[] { f.Vote.Id }, transition.Record.StaleVoteIds);
        Assert.False(transition.Record.ApplicantRevisionChanged);
        Assert.Equal(f.State.PriorJournal.Decisions, ImmutableArray.Create(f.Vote));
        Assert.Empty(transition.NewJournal.Decisions); Assert.Null(transition.NewJournal.Authorization);
        Assert.Contains(f.Prior.Id, transition.NewJournal.KnownIds); Assert.Contains(f.Vote.Id, transition.NewJournal.KnownIds);
        var replacement = transition.Record.Replacement;
        var now = replacement.RequestedAt.AddSeconds(1);
        var old = new PeriodTransferAccess(replacement, TransferSide.Original, f.Old with { SessionId = Id() }, true, true, true);
        var next = new PeriodTransferAccess(replacement, TransferSide.New, f.New, false, true, true);
        var authorize = PeriodResponsibilityTransfer.Authorize(replacement, f.State.Current, transition.NewJournal, Id(), old, next, now);
        Assert.Equal(PeriodTransferStatus.Pending, authorize.Status);
        var reuse = PeriodResponsibilityTransfer.Decide(replacement, f.State.Current, transition.NewJournal,
            TransferSide.Original, f.Vote.Id, TransferVote.Approve, old, now);
        Assert.Equal(PeriodTransferStatus.AlreadyDecided, reuse.Status);
        var vote1 = Assert.IsType<PeriodTransferDecision>(PeriodResponsibilityTransfer.Decide(replacement, f.State.Current,
            transition.NewJournal, TransferSide.Original, Id(), TransferVote.Approve, old, now).NewlyRecorded);
        var ledger1 = transition.NewJournal with { Decisions = [vote1], KnownIds = transition.NewJournal.KnownIds.Add(vote1.Id) };
        Assert.Equal(PeriodTransferStatus.Pending, PeriodResponsibilityTransfer.Authorize(replacement, f.State.Current,
            ledger1, Id(), old, next, now).Status);
        var vote2 = Assert.IsType<PeriodTransferDecision>(PeriodResponsibilityTransfer.Decide(replacement, f.State.Current,
            ledger1, TransferSide.New, Id(), TransferVote.Approve, next with { IsCaller = true }, now).NewlyRecorded);
        var ledger2 = ledger1 with { Decisions = [vote1, vote2], KnownIds = ledger1.KnownIds.Add(vote2.Id) };
        Assert.Equal(PeriodTransferStatus.Authorized, PeriodResponsibilityTransfer.Authorize(replacement, f.State.Current,
            ledger2, Id(), old, next, now).Status);
    }

    [Fact]
    public void CurrentRightAndActualPersonalCallerAreMandatoryEvenForReplay()
    {
        var f = new Fixture(); var access = f.Access();
        foreach (var denied in new[] { access with { IsCaller = false }, access with { PersonalSessionActive = false },
            access with { MayRestart = false }, access with { For = f.Intent with { RestartId = Id() } },
            access with { CurrentBasis = f.Basis with { CurrentApplicant = f.Basis.CurrentApplicant with { WorkplaceStamp = Digest('A') } } },
            access with { Signer = f.New with { Workplace = f.New.Workplace with { BranchId = Id() } } },
            access with { Signer = f.New with { Workplace = f.New.Workplace with { CompanyId = Id() } } },
            access with { Signer = f.New with { Workplace = f.Basis.CurrentApplicant } },
            access with { Side = TransferSide.Original } })
            NoChange(f.Restart(access: denied), TransferRestartStatus.Denied);
        var transition = f.Restart(access: access).NewTransition!;
        var after = f.Apply(f.State, transition);
        NoChange(f.Restart(after, access with { MayRestart = false }), TransferRestartStatus.Denied);
        NoChange(f.Restart(after, access with { PersonalSessionActive = false }), TransferRestartStatus.Denied);
    }

    [Fact]
    public void StalenessMustBeDerivedFromCurrentExactVoteWitnessOrApplicantRevision()
    {
        var f = new Fixture(); var active = new TransferVoteCurrent(f.Vote, TransferVoteEvidence.Current, TransferVoteEvidence.Current, f.Old);
        var valid = f.State with { Votes = [active] };
        NoChange(f.Restart(valid), TransferRestartStatus.NotStale);
        NoChange(f.Restart(f.State with { Votes = [] }), TransferRestartStatus.Invalid);
        NoChange(f.Restart(f.State with { Votes = [active with { Vote = f.Vote with { Id = Id() } }] }), TransferRestartStatus.Invalid);
        NoChange(f.Restart(f.State with { Votes = [active with { CurrentSigner = f.New }] }), TransferRestartStatus.Invalid);
        NoChange(f.Restart(f.State with { Votes = [active with { CurrentSigner = null }] }), TransferRestartStatus.Invalid);
        var changed = valid with { Current = valid.Current with { Basis = f.Basis with {
            CurrentApplicant = f.Basis.CurrentApplicant with { WorkplaceStamp = Digest('A') } } } };
        var result = f.Restart(changed); Assert.Equal(TransferRestartStatus.Restarted, result.Status);
        Assert.True(result.Record!.ApplicantRevisionChanged); Assert.Empty(result.Record.StaleVoteIds);
        var revoked = valid with { Votes = [active with { Authority = TransferVoteEvidence.Stale }] };
        Assert.Equal(TransferRestartStatus.Restarted, f.Restart(revoked).Status);
        var rotated = valid with { Votes = [active with { Session = TransferVoteEvidence.Stale, CurrentSigner = f.Old with { SessionId = Id() } }] };
        Assert.Equal(TransferRestartStatus.Restarted, f.Restart(rotated).Status);
    }

    [Fact]
    public void UnknownOrContradictoryEvidenceNeverRestartsEvenWithProvenApplicantRevisionChange()
    {
        var f = new Fixture();
        var current = new TransferVoteCurrent(f.Vote, TransferVoteEvidence.Current, TransferVoteEvidence.Current, f.Old);
        var changed = f.State with { Current = f.State.Current with { Basis = f.Basis with {
            CurrentApplicant = f.Basis.CurrentApplicant with { WorkplaceStamp = Digest('A') } } } };
        foreach (var unknown in new[] {
            current with { Session = TransferVoteEvidence.Indeterminate, CurrentSigner = null },
            current with { Authority = TransferVoteEvidence.Indeterminate },
            current with { Session = TransferVoteEvidence.Stale, Authority = TransferVoteEvidence.Indeterminate, CurrentSigner = null },
            current with { Session = (TransferVoteEvidence)0 },
            current with { Authority = (TransferVoteEvidence)99 },
            current with { CurrentSigner = null },
            current with { CurrentSigner = f.Old with { PermissionRevision = f.Old.PermissionRevision - 1 } },
            current with { Session = TransferVoteEvidence.Stale, CurrentSigner = f.Old with { PermissionRevision = f.Old.PermissionRevision - 1 } },
            current with { CurrentSigner = f.Old with { SessionId = Id() } },
            current with { CurrentSigner = f.Old with { Workplace = f.Old.Workplace with { BranchId = Id() } } } })
        {
            NoChange(f.Restart(f.State with { Votes = [unknown] }), TransferRestartStatus.Invalid);
            NoChange(f.Restart(changed with { Votes = [unknown] }), TransferRestartStatus.Invalid);
        }
        NoChange(f.Restart(changed with { Votes = [] }), TransferRestartStatus.Invalid);

        // The actual bearer generation and direct right are both proven
        // current, but the pinned exact authorization epoch changed.
        var epochChanged = current with { CurrentSigner = f.Old with { PermissionRevision = f.Old.PermissionRevision + 1 } };
        var restarted = f.Restart(f.State with { Votes = [epochChanged] });
        Assert.Equal(TransferRestartStatus.Restarted, restarted.Status);
        Assert.Equal(new[] { f.Vote.Id }, restarted.Record!.StaleVoteIds);

        // Lost reply is not permission to accept missing current witnesses.
        var initial = f.Restart();
        var after = f.Apply(f.State, initial.NewTransition!);
        NoChange(f.Restart(after with { Votes = [current with { Session = TransferVoteEvidence.Indeterminate }] }),
            TransferRestartStatus.Invalid);
        NoChange(f.Restart(after with { Votes = [current with { CurrentSigner = f.Old with { PermissionRevision = f.Old.PermissionRevision - 1 } }] }),
            TransferRestartStatus.Invalid);
    }

    [Fact]
    public void DifferentVersionRecipientOrBranchAndBusyOrUnmatchedReservationNeverRelease()
    {
        var f = new Fixture();
        foreach (var basis in new[] { f.Basis with { Successor = f.Basis.Successor with { Delivery = f.Basis.Successor.Delivery with { Version = 4 } } },
            f.Basis with { Successor = f.Basis.Successor with { Delivery = f.Basis.Successor.Delivery with { BranchId = Id() } } },
            f.Basis with { Original = f.Basis.Original with { Delivery = f.Basis.Original.Delivery with { Recipient = PeriodRecipient.Projects } } },
            f.Basis with { Original = f.Basis.Original with { PayloadKey = Digest('A') } } })
            NoChange(f.Restart(f.State with { Current = f.State.Current with { Basis = basis } }), TransferRestartStatus.BasisChanged);
        NoChange(f.Restart(f.State with { Current = f.State.Current with { NoActiveAttempt = false } }), TransferRestartStatus.Busy);
        NoChange(f.Restart(f.State with { Current = f.State.Current with { OriginalSealVerified = false } }), TransferRestartStatus.Busy);
        NoChange(f.Restart(f.State with { ActiveReservation = f.State.ActiveReservation with { Id = Id() } }), TransferRestartStatus.Busy);
    }

    [Fact]
    public void ExactExistingRecipientPredecessorIsPinnedWithoutSkippingOrReusingItsIds()
    {
        var f = new Fixture(hasPredecessor: true);
        var head = f.Basis.Head!.Value;
        Assert.Equal(TransferRestartStatus.Restarted, f.Restart().Status);
        var changed = f.State with { Current = f.State.Current with { Basis = f.Basis with { Head = head with { ReceiptId = Id() } } } };
        NoChange(f.Restart(changed), TransferRestartStatus.BasisChanged);
        var missing = f.State with { Current = f.State.Current with { Basis = f.Basis with { Head = null } } };
        NoChange(f.Restart(missing), TransferRestartStatus.BasisChanged);
        NoChange(f.Restart(intent: f.Intent with { ReplacementId = head.PeriodId }), TransferRestartStatus.Invalid);
        NoChange(f.Restart(intent: f.Intent with { RestartId = head.ReceiptId }), TransferRestartStatus.Invalid);
    }

    [Fact]
    public void ReceiptConsumedReservationCompetingAuthorizationAndExplicitRejectionAreTerminal()
    {
        var f = new Fixture();
        NoChange(f.Restart(f.State with { Current = f.State.Current with { OriginalUnreceived = false } }), TransferRestartStatus.Terminal);
        NoChange(f.Restart(f.State with { Current = f.State.Current with { SuccessorUnreceived = false } }), TransferRestartStatus.Terminal);
        NoChange(f.Restart(f.State with { ActiveReservation = f.State.ActiveReservation with { Consumed = true } }), TransferRestartStatus.Terminal);
        NoChange(f.Restart(f.State with { PriorJournal = f.State.PriorJournal with { CompetingAuthorization = true } }), TransferRestartStatus.Terminal);
        var refusal = f.Vote with { Vote = TransferVote.Reject };
        NoChange(f.Restart(f.State with { PriorJournal = f.State.PriorJournal with { Decisions = [refusal] },
            Votes = [new(refusal, TransferVoteEvidence.Stale, TransferVoteEvidence.Current, null)] }), TransferRestartStatus.Terminal);
    }

    [Fact]
    public void AlreadyAuthorizedOldJournalNeverRestartsEvenIfPriorSignerLaterLogsOut()
    {
        var f = new Fixture(); var afterVote = Now.AddSeconds(2);
        var old = new PeriodTransferAccess(f.Prior, TransferSide.Original, f.Old, false, true, true);
        var next = new PeriodTransferAccess(f.Prior, TransferSide.New, f.New, true, true, true);
        var nextVote = Assert.IsType<PeriodTransferDecision>(PeriodResponsibilityTransfer.Decide(f.Prior, f.State.Current,
            f.State.PriorJournal, TransferSide.New, Id(), TransferVote.Approve, next, afterVote).NewlyRecorded);
        var both = f.State.PriorJournal with { Decisions = [f.Vote, nextVote], KnownIds = f.State.PriorJournal.KnownIds.Add(nextVote.Id) };
        var authorization = Assert.IsType<PeriodTransferAuthorization>(PeriodResponsibilityTransfer.Authorize(f.Prior,
            f.State.Current, both, Id(), old, next, afterVote).NewlyAuthorized);
        var authorized = both with { Authorization = authorization, KnownIds = both.KnownIds.Add(authorization.Id) };
        NoChange(f.Restart(f.State with { PriorJournal = authorized, Votes = [new(f.Vote, TransferVoteEvidence.Stale, TransferVoteEvidence.Current, null),
            new(nextVote, TransferVoteEvidence.Current, TransferVoteEvidence.Current, f.New)] }), TransferRestartStatus.Terminal);
    }

    [Fact]
    public void MissingSecondVoteOrAgeAloneIsNotStaleAndNoReceiptCanBeInferred()
    {
        var f = new Fixture();
        var noVotes = f.State with { PriorJournal = f.State.PriorJournal with { Decisions = [] }, Votes = [] };
        NoChange(f.Restart(noVotes, now: Now.AddDays(1)), TransferRestartStatus.NotStale);
        NoChange(f.Restart(f.State with { Votes = [new(f.Vote, TransferVoteEvidence.Current, TransferVoteEvidence.Current, f.Old)] }, now: Now.AddDays(1)),
            TransferRestartStatus.NotStale);
        NoChange(f.Restart(f.State with { Current = f.State.Current with { OriginalUnreceived = false } }),
            TransferRestartStatus.Terminal);
    }

    [Fact]
    public void HistoricalIdentityCollisionsAndFutureVoteAreRejected()
    {
        var f = new Fixture();
        foreach (var intent in new[] { f.Intent with { RestartId = f.Prior.Id }, f.Intent with { RestartId = f.Vote.Id },
            f.Intent with { ReplacementId = f.Intent.RestartId }, f.Intent with { ReplacementReservationId = f.Basis.Original.Delivery.PeriodId },
            f.Intent with { PriorReservationId = f.Vote.Id } })
            NoChange(f.Restart(intent: intent), TransferRestartStatus.Invalid);
        var used = f.State with { PriorJournal = f.State.PriorJournal with { KnownIds = f.State.PriorJournal.KnownIds.Add(f.Intent.RestartId) } };
        NoChange(f.Restart(used), TransferRestartStatus.Busy);
        NoChange(f.Restart(now: Now), TransferRestartStatus.Invalid);
    }

    [Fact]
    public async Task CompareAndSetAdapterModelAcceptsOneConcurrentRestartAndLostReplyDoesNotResetAgain()
    {
        var f = new Fixture(); var access = f.Access(); var gate = new object(); var snapshot = f.State;
        var second = f.Intent with { RestartId = Id(), ReplacementId = Id(), ReplacementReservationId = Id() };
        var secondAccess = f.Access(second);
        var results = await Task.WhenAll(new[] { (f.Intent, access), (second, secondAccess) }.Select(item => Task.Run(() =>
        {
            lock (gate) // Simulates the required atomic exact original-recipient reservation CAS; no DB claim.
            {
                var result = f.Restart(snapshot, item.Item2, item.Item1);
                if (result.NewTransition is { } transition) snapshot = f.Apply(snapshot, transition);
                return (item, result);
            }
        })));
        var winner = Assert.Single(results, r => r.result.Status == TransferRestartStatus.Restarted);
        Assert.Single(results, r => r.result.Status == TransferRestartStatus.Busy);
        var replay = f.Restart(snapshot, winner.item.Item2, winner.item.Item1);
        Assert.Equal(TransferRestartStatus.Replay, replay.Status);
        Assert.Equal(winner.result.Record, replay.Record); Assert.Null(replay.NewTransition);
        Assert.Equal(f.State.PriorJournal.Decisions, snapshot.PriorJournal.Decisions);
        NoChange(f.Restart(snapshot with { ActiveReservation = snapshot.ActiveReservation with { Consumed = true } },
            winner.item.Item2, winner.item.Item1), TransferRestartStatus.Terminal);
        NoChange(f.Restart(snapshot with { ExistingRestart = snapshot.ExistingRestart! with { StaleVoteIds = [] } },
            winner.item.Item2, winner.item.Item1), TransferRestartStatus.Busy);
    }
}
