using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CraftOS.FieldService;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class MobileConflictReviewTests
{
    private static Guid Id() => Guid.NewGuid();
    private static string Digest(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private sealed class Fixture
    {
        internal readonly ConflictWorkScope Scope = new(new(Id(), Id(), Id(), Id(), Id(), Id(), Id(), 4, Id(), Id(), Id(), Id()),
            Id(), Id(), Id(), Id(), 2, 9, Digest("workplace").ToUpperInvariant());
        internal readonly TerminalConflictReceipt Original;
        internal readonly ConflictServerState Server;
        internal readonly ManualConflictAccess Access;
        internal readonly ManualConflictLedger Ledger;

        internal Fixture(CriticalOperationKind kind = CriticalOperationKind.Material)
        {
            var operation = new ConflictOperation(Scope, kind, Id(), Id(), 7, Digest("lokale Absicht"));
            Server = new(Scope, kind, operation.TargetId, 8, Digest("Serverstand"));
            Original = new(Id(), operation, ConflictReceiptState.Conflict, Server);
            Access = new(Scope, Original, true, true, true, true, true, true);
            Ledger = new(Scope.Profile, [], ImmutableHashSet.Create(operation.OperationId), ImmutableHashSet.Create(Original.ReceiptId));
        }

        internal ManualConflictBasis Basis => MobileConflictReview.Compare(Original, Server, Access)!.Value;
        internal ManualConflictRequest Abandon() => new(Id(), Basis, ManualConflictChoice.Abandon);
        internal ManualConflictRequest Retry() => new(Id(), Basis, ManualConflictChoice.RetryAsNew,
            Id(), Original.Operation.PayloadDigest);
        internal ManualConflictRequest Replace() => new(Id(), Basis, ManualConflictChoice.ReplaceAsNew,
            Id(), Digest("neue Absicht"));
        internal ManualConflictResult Decide(ManualConflictRequest request, ManualConflictLedger? ledger = null,
            ConflictServerState? server = null, ManualConflictAccess? current = null) =>
            MobileConflictReview.Decide(Original, server ?? Server, current ?? Access, ledger ?? Ledger, request);
        internal ManualConflictLedger Recorded(ManualConflictDecision decision)
        {
            var known = Ledger.KnownOperationIds;
            if (decision.PreparedOperation is ConflictOperation prepared) known = known.Add(prepared.OperationId);
            return Ledger with { Decisions = [decision], KnownOperationIds = known };
        }
    }

    private static void Rejected(ManualConflictResult result, ConflictDecisionStatus status)
    {
        Assert.Equal(status, result.Status);
        Assert.Null(result.Decision);
        Assert.Null(result.NewlyPrepared);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ExplicitAbandonNeverReopensOrChangesOriginal(int kind)
    {
        var f = new Fixture((CriticalOperationKind)kind);
        var request = f.Abandon();
        var decision = f.Decide(request);
        Assert.Equal(ConflictDecisionStatus.Accepted, decision.Status);
        Assert.Equal(f.Original, decision.Decision!.Request.Basis.Original);
        Assert.Equal(ConflictReceiptState.Conflict, f.Original.State);
        Assert.Null(decision.NewlyPrepared);
        Assert.Null(decision.Decision.PreparedOperation);
        var ledger = f.Recorded(decision.Decision);
        var replay = f.Decide(request, ledger);
        Assert.Equal(ConflictDecisionStatus.Replay, replay.Status);
        Assert.Same(decision.Decision, replay.Decision);
        Assert.Null(replay.NewlyPrepared);
        Rejected(f.Decide(f.Retry(), ledger), ConflictDecisionStatus.AlreadyDecided);
    }

    [Fact]
    public void RetryIsExplicitNewIdAndPinnedRevisionReplayOnlyReturnsDecision()
    {
        var f = new Fixture();
        var request = f.Retry();
        var original = f.Original;
        var result = f.Decide(request);
        Assert.Equal(ConflictDecisionStatus.Accepted, result.Status);
        var next = result.NewlyPrepared!.Value;
        Assert.NotEqual(original.Operation.OperationId, next.OperationId);
        Assert.Equal(request.NewOperationId, next.OperationId);
        Assert.Equal(f.Server.Revision, next.ExpectedRevision);
        Assert.Equal(original.Operation.PayloadDigest, next.PayloadDigest);
        Assert.Equal(original.Operation.Scope, next.Scope);
        Assert.Equal(original.Operation.Kind, next.Kind);
        Assert.Equal(original.Operation.TargetId, next.TargetId);
        Assert.Equal(original, result.Decision!.Request.Basis.Original);

        var ledger = f.Recorded(result.Decision);
        var later = f.Server with { Revision = 9, PayloadDigest = Digest("späterer Stand") };
        var replay = f.Decide(request, ledger, later);
        Assert.Equal(ConflictDecisionStatus.Replay, replay.Status);
        Assert.Same(result.Decision, replay.Decision);
        Assert.Null(replay.NewlyPrepared);
        Rejected(f.Decide(request with { NewPayloadDigest = Digest("changed"), Choice = ManualConflictChoice.ReplaceAsNew }, ledger),
            ConflictDecisionStatus.AlreadyDecided);
        Rejected(f.Decide(request, ledger with { KnownOperationIds = f.Ledger.KnownOperationIds }),
            ConflictDecisionStatus.AlreadyDecided);
    }

    [Fact]
    public void ReplacementIsSeparateIntentAndChangedRevisionDemandsFreshReview()
    {
        var f = new Fixture(CriticalOperationKind.Money);
        var request = f.Replace();
        var latest = f.Server with { Revision = 11, PayloadDigest = Digest("neuer Serverstand") };
        Rejected(f.Decide(request, server: latest), ConflictDecisionStatus.Stale);
        var current = MobileConflictReview.Compare(f.Original, latest, f.Access)!.Value;
        Assert.Equal(f.Original.ConflictServer, current.Original.ConflictServer);
        Assert.Equal(latest, current.Server);
        var result = f.Decide(request with { Basis = current }, server: latest);
        Assert.Equal(ConflictDecisionStatus.Accepted, result.Status);
        Assert.Equal(latest.Revision, result.NewlyPrepared!.Value.ExpectedRevision);
        Assert.Equal(request.NewPayloadDigest, result.NewlyPrepared.Value.PayloadDigest);
        Assert.Equal(CriticalOperationKind.Money, result.NewlyPrepared.Value.Kind);
        var ledger = f.Recorded(result.Decision!);
        // Earlier current state is a rollback, not a valid historical replay.
        Rejected(f.Decide(result.Decision!.Request, ledger, f.Server), ConflictDecisionStatus.Stale);
        var corrupt = latest with { PayloadDigest = Digest("other same rev") };
        Rejected(f.Decide(result.Decision.Request, ledger, corrupt), ConflictDecisionStatus.Stale);
    }

    [Fact]
    public void ExactCurrentAuthorityIsRequiredBeforeAnyComparisonOrReplay()
    {
        var f = new Fixture();
        var request = f.Retry();
        var ledger = f.Recorded(f.Decide(request).Decision!);
        var variants = new[] {
            f.Scope with { Work = f.Scope.Work with { TenantId = Id() } },
            f.Scope with { Work = f.Scope.Work with { CompanyId = Id() } },
            f.Scope with { Work = f.Scope.Work with { BranchId = Id() } },
            f.Scope with { Work = f.Scope.Work with { UserId = Id() } },
            f.Scope with { Work = f.Scope.Work with { MembershipId = Id() } },
            f.Scope with { EmployeeId = Id() },
            f.Scope with { DeviceId = Id() },
            f.Scope with { AppointmentId = Id() },
            f.Scope with { AssignmentId = Id() },
            f.Scope with { AssignmentRevision = 3 },
            f.Scope with { AllocationRevision = 10 },
            f.Scope with { WorkplaceStamp = Digest("changed and returned").ToUpperInvariant() },
            f.Scope with { Work = f.Scope.Work with { OrderId = Id() } },
            f.Scope with { Work = f.Scope.Work with { PlanRevision = 5 } },
            f.Scope with { Work = f.Scope.Work with { SiteId = Id() } }
        };
        foreach (var scope in variants)
        {
            var wrong = f.Access with { Scope = scope };
            Assert.Null(MobileConflictReview.Compare(f.Original, f.Server, wrong));
            Rejected(f.Decide(request, current: wrong), ConflictDecisionStatus.Denied);
            Rejected(f.Decide(request, ledger, current: wrong), ConflictDecisionStatus.Denied);
        }
        Assert.Null(MobileConflictReview.Compare(f.Original, f.Server, null));
        Assert.Null(MobileConflictReview.Compare(f.Original, f.Server, f.Access with { MayCompare = false }));
        foreach (var access in new[] { f.Access with { PersonalSessionActive = false },
            f.Access with { DeviceAuthorized = false }, f.Access with { Assigned = false } })
        {
            Assert.Null(MobileConflictReview.Compare(f.Original, f.Server, access));
            Rejected(f.Decide(request, ledger, current: access), ConflictDecisionStatus.Denied);
        }
        Rejected(f.Decide(request, ledger, current: f.Access with { MayDecide = false }), ConflictDecisionStatus.Denied);
        Rejected(f.Decide(request, ledger, current: f.Access with { MayPrepareNew = false }), ConflictDecisionStatus.Denied);
        Assert.Equal(ConflictDecisionStatus.Accepted, f.Decide(f.Abandon(), current: f.Access with { MayPrepareNew = false }).Status);
    }

    [Fact]
    public void AuthorityForOneReceiptCannotCompareOrDecideAnotherTargetKindOrOperationInSameAssignment()
    {
        var f = new Fixture();
        var request = f.Retry();
        var booked = f.Recorded(f.Decide(request).Decision!);
        var anotherKind = f.Original.Operation with { Kind = CriticalOperationKind.Money };
        var anotherTarget = f.Original.Operation with { TargetId = Id() };
        var alternatives = new[] {
            f.Original with { Operation = anotherKind, ConflictServer = f.Server with { Kind = anotherKind.Kind } },
            f.Original with { Operation = anotherTarget, ConflictServer = f.Server with { TargetId = anotherTarget.TargetId } },
            f.Original with { ReceiptId = Id() },
            f.Original with { Operation = f.Original.Operation with { OperationId = Id() } },
            f.Original with { Operation = f.Original.Operation with { PayloadDigest = Digest("changed bytes") } },
            f.Original with { ConflictServer = f.Server with { Revision = 9 } }
        };
        foreach (var other in alternatives)
        {
            Assert.Null(MobileConflictReview.Compare(other, other.ConflictServer, f.Access));
            var otherRequest = new ManualConflictRequest(Id(), new(other, other.ConflictServer), ManualConflictChoice.Abandon);
            Rejected(MobileConflictReview.Decide(other, other.ConflictServer, f.Access, f.Ledger, otherRequest),
                ConflictDecisionStatus.Denied);
            // Even the exact historical replay of the original is denied when
            // the trusted current grant was obtained for a different receipt.
            var wrong = f.Access with { For = other };
            Assert.Null(MobileConflictReview.Compare(f.Original, f.Server, wrong));
            Rejected(f.Decide(request, booked, current: wrong), ConflictDecisionStatus.Denied);
        }
    }

    [Fact]
    public void HistoricalReceiptIdentifiersAreReservedEvenBeforeThoseConflictsAreDecided()
    {
        var f = new Fixture();
        var request = f.Retry();
        Rejected(f.Decide(request, f.Ledger with { KnownReceiptIds = ImmutableHashSet<Guid>.Empty }),
            ConflictDecisionStatus.Invalid);
        Rejected(f.Decide(request, f.Ledger with { KnownReceiptIds = f.Ledger.KnownReceiptIds.Add(request.DecisionId) }),
            ConflictDecisionStatus.Invalid);
        var oldReceipt = request.NewOperationId!.Value;
        Rejected(f.Decide(request, f.Ledger with { KnownReceiptIds = f.Ledger.KnownReceiptIds.Add(oldReceipt) }),
            ConflictDecisionStatus.AlreadyDecided);
        var prior = f.Recorded(f.Decide(request).Decision!);
        Rejected(f.Decide(request, prior with { KnownReceiptIds = prior.KnownReceiptIds.Add(oldReceipt) }),
            ConflictDecisionStatus.AlreadyDecided);

        var formerScope = f.Scope with { Work = f.Scope.Work with { BranchId = Id(), OrderId = Id() } };
        var former = f.Original with { ReceiptId = oldReceipt,
            Operation = f.Original.Operation with { Scope = formerScope, OperationId = Id() },
            ConflictServer = f.Server with { Scope = formerScope } };
        var formerDecision = new ManualConflictDecision(
            new(Id(), new(former, former.ConflictServer), ManualConflictChoice.Abandon), null);
        // Corrupt/incomplete known-set input must not allow collision either.
        Rejected(f.Decide(request, f.Ledger with { Decisions = [formerDecision] }),
            ConflictDecisionStatus.AlreadyDecided);
        Rejected(f.Decide(request with { DecisionId = oldReceipt, NewOperationId = Id() },
            f.Ledger with { Decisions = [formerDecision] }), ConflictDecisionStatus.Invalid);
    }

    [Fact]
    public void OnlyTerminalMatchingCriticalReceiptAndCoherentSnapshotAreComparable()
    {
        var f = new Fixture();
        foreach (var original in new[] {
            f.Original with { State = ConflictReceiptState.Acknowledged },
            f.Original with { State = ConflictReceiptState.Pending },
            f.Original with { ReceiptId = Guid.Empty },
            f.Original with { Operation = f.Original.Operation with { Kind = (CriticalOperationKind)0 } },
            f.Original with { Operation = f.Original.Operation with { PayloadDigest = "fake" } },
            f.Original with { ConflictServer = f.Server with { TargetId = Id() } }
        }) Assert.Null(MobileConflictReview.Compare(original, f.Server, f.Access with { For = original }));
        foreach (var server in new[] {
            f.Server with { Revision = 7 },
            f.Server with { PayloadDigest = Digest("different same revision") },
            f.Server with { TargetId = Id() },
            f.Server with { Kind = CriticalOperationKind.Money },
            f.Server with { Scope = f.Scope with { DeviceId = Id() } },
            f.Server with { Revision = 9, PayloadDigest = new string('A', 64) }
        })
        {
            Assert.Null(MobileConflictReview.Compare(f.Original, server, f.Access));
            Rejected(f.Decide(f.Abandon(), server: server), ConflictDecisionStatus.Invalid);
        }
    }

    [Fact]
    public void DecisionAndNewOperationIdentifiersCannotBeReusedOrSmuggled()
    {
        var f = new Fixture();
        var retry = f.Retry();
        foreach (var request in new[] {
            retry with { DecisionId = Guid.Empty },
            retry with { DecisionId = f.Original.Operation.OperationId },
            retry with { NewOperationId = f.Original.Operation.OperationId },
            retry with { NewOperationId = f.Original.ReceiptId },
            retry with { NewOperationId = retry.DecisionId },
            retry with { NewOperationId = null },
            retry with { NewPayloadDigest = Digest("modified") },
            retry with { Choice = ManualConflictChoice.ReplaceAsNew },
            retry with { Choice = ManualConflictChoice.Abandon },
            retry with { Choice = (ManualConflictChoice)0 },
            retry with { Basis = retry.Basis with { Original = f.Original with { ReceiptId = Id() } } }
        }) Rejected(f.Decide(request), ConflictDecisionStatus.Invalid);

        Rejected(f.Decide(retry, f.Ledger with { KnownOperationIds = ImmutableHashSet<Guid>.Empty }), ConflictDecisionStatus.Invalid);
        Rejected(f.Decide(retry, f.Ledger with { KnownOperationIds = f.Ledger.KnownOperationIds.Add(retry.DecisionId) }),
            ConflictDecisionStatus.Invalid);
        var collision = f.Ledger with { KnownOperationIds = f.Ledger.KnownOperationIds.Add(retry.NewOperationId!.Value) };
        Rejected(f.Decide(retry, collision), ConflictDecisionStatus.AlreadyDecided);
        var recorded = f.Recorded(f.Decide(retry).Decision!);
        Rejected(f.Decide(f.Retry(), recorded), ConflictDecisionStatus.AlreadyDecided);
        Rejected(f.Decide(retry, recorded with { Decisions = [recorded.Decisions[0], recorded.Decisions[0]] }),
            ConflictDecisionStatus.Invalid);
        Rejected(f.Decide(retry, f.Ledger with { Profile = f.Scope.Profile with { DeviceId = Id() } }),
            ConflictDecisionStatus.Invalid);
    }

    [Fact]
    public void DecisionIdAndNewOperationIdReservedAcrossOrdersWithinSameDeviceProfile()
    {
        var f = new Fixture();
        // Profile identity survives branch/employee reassignment, so historical
        // identifiers remain reserved despite changed access pins.
        var otherScope = f.Scope with { Work = f.Scope.Work with { OrderId = Id(), BranchId = Id() },
            EmployeeId = Id(), WorkplaceStamp = Digest("historical").ToUpperInvariant() };
        var otherOperation = f.Original.Operation with { Scope = otherScope, OperationId = Id() };
        var otherServer = f.Server with { Scope = otherScope };
        var other = f.Original with { ReceiptId = Id(), Operation = otherOperation, ConflictServer = otherServer };
        var request = f.Retry();
        var otherDecision = new ManualConflictDecision(
            new(request.DecisionId, new(other, otherServer), ManualConflictChoice.Abandon), null);
        var shared = f.Ledger with { Decisions = [otherDecision] };
        Rejected(f.Decide(request, shared), ConflictDecisionStatus.AlreadyDecided);
        var reserved = otherOperation with { OperationId = request.NewOperationId!.Value };
        shared = shared with { Decisions = [otherDecision with { Request = otherDecision.Request with { DecisionId = Id() },
            PreparedOperation = reserved }] };
        Rejected(f.Decide(request, shared), ConflictDecisionStatus.AlreadyDecided);
        var foreign = other with { Operation = otherOperation with { Scope = otherScope with { DeviceId = Id() } } };
        var foreignLedger = shared with { Decisions = [otherDecision with { Request = otherDecision.Request with {
            Basis = new(foreign, otherServer) } }] };
        Rejected(f.Decide(request, foreignLedger), ConflictDecisionStatus.Denied);
    }
}
