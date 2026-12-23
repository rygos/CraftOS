using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PeriodResponsibilityTransferTests
{
    private static Guid Id() => Guid.NewGuid();
    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private sealed class Fixture
    {
        internal readonly PeriodTransferBasis Basis;
        internal readonly PeriodTransferState State;
        internal readonly PeriodTransferRequest Request;
        internal readonly PeriodTransferJournal Empty;
        internal readonly PeriodTransferAccess Old, New;

        internal Fixture(PeriodRecipient target = PeriodRecipient.Payroll, bool hasPredecessor = false)
        {
            var tenant = Id();
            var company = Id();
            var oldBranch = Id();
            var newBranch = Id();
            var employee = Id();
            var account = Id();
            var member = Id();
            var previous = hasPredecessor ? Id() : (Guid?)null;
            var old = new PeriodDelivery(tenant, company, Id(), target, oldBranch, employee, account, member,
                "2026-11", hasPredecessor ? 3 : 1, previous, Digest("historical time basis"));
            var next = old with { PeriodId = Id(), BranchId = newBranch, Version = old.Version + 2,
                PreviousId = old.PeriodId, SourceKey = Digest("successor time basis") };
            var series = previous ?? old.PeriodId;
            var predecessor = hasPredecessor
                ? new TransferInboxHead(tenant, company, target, series, old.Month, previous!.Value, 1, Id())
                : (TransferInboxHead?)null;
            Basis = new(new(old, series, 1, Digest("old projection"), Id()),
                new(next, series, 1, Digest("next projection"), Id()),
                new(tenant, company, newBranch, account, member, employee, Digest("new personal workplace")), predecessor);
            State = new(Basis, true, true, true, true, true, true, true, true, true);
            Request = new(Id(), Basis, Now);
            Empty = new(Request, [], null, ImmutableHashSet.Create(Request.Id), false);
            Old = new(Request, TransferSide.Original,
                new(new(tenant, company, oldBranch, Id(), Id(), Id(), Digest("old reviewer")), Id(), 7),
                true, true, true);
            New = new(Request, TransferSide.New,
                new(new(tenant, company, newBranch, Id(), Id(), Id(), Digest("new reviewer")), Id(), 7),
                true, true, true);
        }

        internal PeriodTransferDecisionResult Decide(TransferSide side, Guid id, TransferVote vote = TransferVote.Approve,
            PeriodTransferJournal? ledger = null, PeriodTransferAccess? access = null, PeriodTransferState? current = null) =>
            PeriodResponsibilityTransfer.Decide(Request, current ?? State, ledger ?? Empty, side, id, vote,
                access ?? (side == TransferSide.Original ? Old : New), Now.AddSeconds(1));

        internal static PeriodTransferJournal Recorded(PeriodTransferJournal ledger, PeriodTransferDecisionResult result)
        {
            Assert.Equal(PeriodTransferStatus.Recorded, result.Status);
            var d = Assert.IsType<PeriodTransferDecision>(result.NewlyRecorded);
            return ledger with { Decisions = ledger.Decisions.Add(d), KnownIds = ledger.KnownIds.Add(d.Id) };
        }

        internal PeriodTransferJournal Both()
        {
            var first = Recorded(Empty, Decide(TransferSide.Original, Id()));
            return Recorded(first, Decide(TransferSide.New, Id(), ledger: first));
        }

        internal PeriodTransferResult Authorize(PeriodTransferJournal journal, Guid id, PeriodTransferAccess? old = null,
            PeriodTransferAccess? next = null, PeriodTransferState? current = null) =>
            PeriodResponsibilityTransfer.Authorize(Request, current ?? State, journal, id, old ?? Old,
                next ?? New with { IsCaller = false }, Now.AddSeconds(2));
    }

    private static void NoVote(PeriodTransferDecisionResult result, PeriodTransferStatus expected)
    {
        Assert.Equal(expected, result.Status);
        Assert.Null(result.Decision);
        Assert.Null(result.NewlyRecorded);
    }

    private static void NoGrant(PeriodTransferResult result, PeriodTransferStatus expected)
    {
        Assert.Equal(expected, result.Status);
        Assert.Null(result.Authorization);
        Assert.Null(result.NewlyAuthorized);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ExactlyTwoDistinctBranchApprovalsAuthorizeOnlyOriginalRecipientAndNoImplicitDelivery(int recipient)
    {
        var f = new Fixture((PeriodRecipient)recipient);
        Assert.True(f.Basis.Valid);
        Assert.True(f.State.Ready);
        var id = Id();
        NoGrant(f.Authorize(f.Empty, id), PeriodTransferStatus.Pending);
        var firstId = Id();
        var firstResult = f.Decide(TransferSide.Original, firstId);
        var first = Fixture.Recorded(f.Empty, firstResult);
        NoGrant(f.Authorize(first, id), PeriodTransferStatus.Pending);
        var replay = f.Decide(TransferSide.Original, firstId, ledger: first);
        Assert.Equal(PeriodTransferStatus.Replay, replay.Status);
        Assert.Same(firstResult.Decision, replay.Decision);
        Assert.Null(replay.NewlyRecorded);
        var secondId = Id();
        var second = Fixture.Recorded(first, f.Decide(TransferSide.New, secondId, ledger: first));
        var result = f.Authorize(second, id);
        Assert.Equal(PeriodTransferStatus.Authorized, result.Status);
        var grant = Assert.IsType<PeriodTransferAuthorization>(result.NewlyAuthorized);
        Assert.Equal(f.Basis.Original, grant.Request.Basis.Original);
        Assert.Equal(f.Basis.Successor, grant.Request.Basis.Successor);
        Assert.Equal((firstId, secondId), (grant.OriginalDecisionId, grant.NewDecisionId));
        Assert.NotEqual(grant.Request.Basis.Original.Delivery.PeriodId, grant.Request.Basis.Successor.Delivery.PeriodId);
        Assert.Equal((PeriodRecipient)recipient, grant.Request.Basis.Original.Delivery.Recipient);
        Assert.Equal(f.Basis.Original.Delivery.BranchId, first.Decisions[0].Signer.Workplace.BranchId);
        Assert.Equal(f.Basis.Successor.Delivery.BranchId, second.Decisions[1].Signer.Workplace.BranchId);

        var stored = second with { Authorization = grant, KnownIds = second.KnownIds.Add(id) };
        var authorizationReplay = f.Authorize(stored, id);
        Assert.Equal(PeriodTransferStatus.Replay, authorizationReplay.Status);
        Assert.Same(grant, authorizationReplay.Authorization);
        Assert.Null(authorizationReplay.NewlyAuthorized);
        NoGrant(f.Authorize(stored, Id()), PeriodTransferStatus.AlreadyDecided);
        NoVote(PeriodResponsibilityTransfer.Decide(f.Request, f.State, stored, TransferSide.New, Id(),
            TransferVote.Approve, f.New, Now.AddSeconds(2)), PeriodTransferStatus.AlreadyDecided);
        Assert.Null(second.Authorization); // immutable prior ledger
    }

    [Fact]
    public void PinBindsExistingApprovedRecipientProjectionAndRejectsChangedSealsOrBranch()
    {
        var f = new Fixture();
        var d = f.Basis.Original.Delivery;
        var submission = new PeriodSubmission(d.TenantId, d.CompanyId, d.EmployeeId, d.PeriodId, d.BranchId,
            d.ApplicantId, d.ApplicantMembershipId, Id(), Now.AddSeconds(-1), d.Month, 10, 20, d.Version,
            d.PreviousId, "preview", d.SourceKey, "{}");
        var approval = new PeriodDecision(d.TenantId, d.CompanyId, d.PeriodId, Id(), Id(), Id(), Id(), Now, true);
        var salary = PeriodProjectionWriter.Seal(submission, d.PeriodId, PeriodRecipient.Payroll, new PeriodDurations("1", "2", "3", "4"));
        var project = PeriodProjectionWriter.Seal(submission, d.PeriodId, PeriodRecipient.Projects, Array.Empty<ReleasedAllocation>());
        var payrollPin = Assert.IsType<TransferDeliveryPin>(TransferDeliveryPin.Bind(d, salary, approval));
        Assert.Equal(d, payrollPin.Delivery);
        Assert.Equal(salary.PayloadKey, payrollPin.PayloadKey);
        Assert.Equal(approval.RequestId, payrollPin.ApprovalRequestId);
        var projectDelivery = d with { Recipient = PeriodRecipient.Projects };
        var projectPin = Assert.IsType<TransferDeliveryPin>(TransferDeliveryPin.Bind(projectDelivery, project, approval));
        Assert.Equal(PeriodRecipient.Projects, projectPin.Delivery.Recipient);
        Assert.NotEqual(payrollPin.PayloadKey, projectPin.PayloadKey);
        Assert.Null(TransferDeliveryPin.Bind(d, project, approval));
        Assert.Null(TransferDeliveryPin.Bind(projectDelivery, salary, approval));
        Assert.Null(TransferDeliveryPin.Bind(d with { BranchId = Id() }, salary, approval));
        Assert.Null(TransferDeliveryPin.Bind(d with { Version = 2 }, salary, approval));
        Assert.Null(TransferDeliveryPin.Bind(d, salary with { PayloadKey = Digest("changed") }, approval));
        Assert.Null(TransferDeliveryPin.Bind(d, salary with { Payload = """{"Work":"9","Travel":"2","Break":"3","Gaps":"4"}""" }, approval));
        foreach (var refused in new[] {
            approval with { Approved = false }, approval with { PeriodId = Id() }, approval with { CompanyId = Id() },
            approval with { ReviewerId = d.EmployeeId }, approval with { ActorId = d.ApplicantId },
            approval with { MembershipId = d.ApplicantMembershipId }, approval with { RequestId = Guid.Empty }
        }) Assert.Null(TransferDeliveryPin.Bind(d, salary, refused));
    }

    [Fact]
    public void NewSideMayConfirmFirstAndLaterBeActualFinalCaller()
    {
        var f = new Fixture(PeriodRecipient.Projects);
        var first = Fixture.Recorded(f.Empty, f.Decide(TransferSide.New, Id()));
        NoGrant(f.Authorize(first, Id(), old: f.Old with { IsCaller = false }, next: f.New), PeriodTransferStatus.Pending);
        var both = Fixture.Recorded(first, f.Decide(TransferSide.Original, Id(), ledger: first));
        var result = f.Authorize(both, Id(), old: f.Old with { IsCaller = false }, next: f.New);
        Assert.Equal(PeriodTransferStatus.Authorized, result.Status);
        Assert.Equal(both.Decisions[0].Id, result.NewlyAuthorized!.NewDecisionId);
        Assert.Equal(both.Decisions[1].Id, result.NewlyAuthorized.OriginalDecisionId);
    }

    [Fact]
    public void NoPredecessorSkipOrWrongRecipientHeadAndNoNumericVersionAssumption()
    {
        var f = new Fixture(PeriodRecipient.Projects, hasPredecessor: true);
        Assert.True(f.Basis.Valid);
        Assert.Equal(3, f.Basis.Original.Delivery.Version);
        Assert.Equal(5, f.Basis.Successor.Delivery.Version);
        Assert.Equal(PeriodTransferStatus.Authorized, f.Authorize(f.Both(), Id()).Status);
        var head = f.Basis.Head!.Value;
        foreach (var invalid in new[] {
            f.Basis with { Head = null },
            f.Basis with { Head = head with { PeriodId = Id() } },
            f.Basis with { Head = head with { Recipient = PeriodRecipient.Payroll } },
            f.Basis with { Head = head with { CompanyId = Id() } },
            f.Basis with { Head = head with { SeriesId = Id() } },
            f.Basis with { Head = head with { Version = 3 } },
            f.Basis with { Head = head with { ReceiptId = Guid.Empty } },
            f.Basis with { Successor = f.Basis.Successor with { Delivery = f.Basis.Successor.Delivery with { PreviousId = head.PeriodId } } }
        })
        {
            Assert.False(invalid.Valid);
            NoGrant(f.Authorize(f.Both(), Id(), current: f.State with { Basis = invalid }), PeriodTransferStatus.Stale);
        }
        var root = new Fixture();
        Assert.False((root.Basis with { Head = head }).Valid);
    }

    [Fact]
    public void CyclicPredecessorOrHeadIdentifyingUnreceivedSuccessorIsNeverValid()
    {
        var f = new Fixture(PeriodRecipient.Projects, hasPredecessor: true);
        var successorId = f.Basis.Successor.Delivery.PeriodId;
        // Apparent version order and all scope pins can be valid while the
        // IDs form a two-node cycle; the alleged head would be the very
        // successor still declared unreceived.
        var cycle = f.Basis with {
            Original = f.Basis.Original with { Delivery = f.Basis.Original.Delivery with { PreviousId = successorId } },
            Head = f.Basis.Head!.Value with { PeriodId = successorId }
        };
        Assert.True(cycle.Original.Valid);
        Assert.True(cycle.Successor.Valid);
        Assert.False(cycle.Valid);
        var erroneousHead = f.Basis with { Head = f.Basis.Head.Value with { PeriodId = successorId } };
        Assert.False(erroneousHead.Valid);
        foreach (var corrupt in new[] { cycle, erroneousHead })
        {
            var current = f.State with { Basis = corrupt };
            Assert.False(current.Ready);
            NoVote(f.Decide(TransferSide.Original, Id(), current: current), PeriodTransferStatus.Stale);
            NoGrant(f.Authorize(f.Both(), Id(), current: current), PeriodTransferStatus.Stale);
        }
        var invalidRequest = f.Request with { Basis = cycle };
        var invalidAccess = f.Old with { For = invalidRequest };
        NoVote(PeriodResponsibilityTransfer.Decide(invalidRequest, f.State with { Basis = cycle },
            f.Empty with { Request = invalidRequest }, TransferSide.Original, Id(), TransferVote.Approve,
            invalidAccess, Now.AddSeconds(1)), PeriodTransferStatus.Denied);
    }

    [Fact]
    public void FutureDatedPersistedVoteOrAuthorizationCannotReplayDuringServerClockRollback()
    {
        var f = new Fixture();
        var id = Id();
        var first = Fixture.Recorded(f.Empty, f.Decide(TransferSide.Original, id));
        // At request time, the persisted first decision is still in the future.
        NoVote(PeriodResponsibilityTransfer.Decide(f.Request, f.State, first, TransferSide.Original, id,
            TransferVote.Approve, f.Old, Now), PeriodTransferStatus.Invalid);
        NoVote(PeriodResponsibilityTransfer.Decide(f.Request, f.State, first, TransferSide.New, Id(),
            TransferVote.Approve, f.New, Now), PeriodTransferStatus.Invalid);
        var voteReplay = PeriodResponsibilityTransfer.Decide(f.Request, f.State, first, TransferSide.Original, id,
            TransferVote.Approve, f.Old, Now.AddSeconds(1));
        Assert.Equal(PeriodTransferStatus.Replay, voteReplay.Status);
        Assert.Null(voteReplay.NewlyRecorded);

        var both = Fixture.Recorded(first, f.Decide(TransferSide.New, Id(), ledger: first));
        var authorityId = Id();
        var issued = f.Authorize(both, authorityId).NewlyAuthorized!;
        var stored = both with { Authorization = issued, KnownIds = both.KnownIds.Add(authorityId) };
        NoGrant(PeriodResponsibilityTransfer.Authorize(f.Request, f.State, stored, authorityId,
            f.Old, f.New with { IsCaller = false }, Now.AddSeconds(1)), PeriodTransferStatus.Invalid);
        NoVote(PeriodResponsibilityTransfer.Decide(f.Request, f.State, stored, TransferSide.Original, id,
            TransferVote.Approve, f.Old, Now.AddSeconds(1)), PeriodTransferStatus.Invalid);
        var replay = PeriodResponsibilityTransfer.Authorize(f.Request, f.State, stored, authorityId,
            f.Old, f.New with { IsCaller = false }, Now.AddSeconds(2));
        Assert.Equal(PeriodTransferStatus.Replay, replay.Status);
        Assert.Same(issued, replay.Authorization);
        Assert.Null(replay.NewlyAuthorized);
    }

    [Fact]
    public void SameCompanySamePersonSameSeriesAndExactlyDifferentBranchesRequired()
    {
        var f = new Fixture();
        var next = f.Basis.Successor;
        foreach (var invalid in new[] {
            next with { Delivery = next.Delivery with { TenantId = Id() } },
            next with { Delivery = next.Delivery with { CompanyId = Id() } },
            next with { Delivery = next.Delivery with { BranchId = f.Basis.Original.Delivery.BranchId } },
            next with { Delivery = next.Delivery with { EmployeeId = Id() } },
            next with { Delivery = next.Delivery with { ApplicantId = Id() } },
            next with { Delivery = next.Delivery with { ApplicantMembershipId = Id() } },
            next with { Delivery = next.Delivery with { Recipient = PeriodRecipient.Projects } },
            next with { Delivery = next.Delivery with { Month = "2026-10" } },
            next with { Delivery = next.Delivery with { Version = 1 } },
            next with { SeriesId = Id() },
            next with { ContractVersion = 2 },
            next with { PayloadKey = "invalid" },
            next with { ApprovalRequestId = Guid.Empty }
        }) Assert.False((f.Basis with { Successor = invalid }).Valid);
        Assert.False((f.Basis with { CurrentApplicant = f.Basis.CurrentApplicant with { BranchId = Id() } }).Valid);
        Assert.False((f.Basis with { CurrentApplicant = f.Basis.CurrentApplicant with { MembershipId = Id() } }).Valid);
    }

    [Fact]
    public void EachDecisionRequiresActualCallerExactRequestSideScopeAndRightsNoSelfApproval()
    {
        var f = new Fixture();
        var signer = f.Old.Signer;
        var person = signer.Workplace;
        foreach (var wrong in new[] {
            f.Old with { For = f.Request with { Id = Id() } },
            f.Old with { Side = TransferSide.New },
            f.Old with { IsCaller = false },
            f.Old with { PersonalSessionActive = false },
            f.Old with { MayConfirm = false },
            f.Old with { Signer = signer with { SessionId = Guid.Empty } },
            f.Old with { Signer = signer with { PermissionRevision = 0 } },
            f.Old with { Signer = signer with { Workplace = person with { TenantId = Id() } } },
            f.Old with { Signer = signer with { Workplace = person with { CompanyId = Id() } } },
            f.Old with { Signer = signer with { Workplace = person with { BranchId = f.Basis.Successor.Delivery.BranchId } } },
            f.Old with { Signer = signer with { Workplace = person with { EmployeeId = f.Basis.CurrentApplicant.EmployeeId } } },
            f.Old with { Signer = signer with { Workplace = person with { AccountId = f.Basis.CurrentApplicant.AccountId } } },
            f.Old with { Signer = signer with { Workplace = person with { MembershipId = f.Basis.CurrentApplicant.MembershipId } } },
            f.Old with { Signer = signer with { Workplace = person with { WorkplaceStamp = "bad" } } }
        }) NoVote(f.Decide(TransferSide.Original, Id(), access: wrong), PeriodTransferStatus.Denied);
        var both = f.Both();
        NoGrant(f.Authorize(both, Id(), old: f.Old with { IsCaller = false }), PeriodTransferStatus.Denied);
        NoGrant(f.Authorize(both, Id(), next: f.New with { IsCaller = true }), PeriodTransferStatus.Denied);
    }

    [Fact]
    public void DifferentSidesCannotConfirmAsSameAccountMembershipPersonOrSession()
    {
        var f = new Fixture();
        var first = Fixture.Recorded(f.Empty, f.Decide(TransferSide.Original, Id()));
        var old = f.Old.Signer;
        var next = f.New.Signer;
        foreach (var duplicate in new[] {
            next with { Workplace = next.Workplace with { AccountId = old.Workplace.AccountId } },
            next with { Workplace = next.Workplace with { MembershipId = old.Workplace.MembershipId } },
            next with { Workplace = next.Workplace with { EmployeeId = old.Workplace.EmployeeId } },
            next with { SessionId = old.SessionId }
        })
        {
            var wrong = f.New with { Signer = duplicate };
            NoVote(f.Decide(TransferSide.New, Id(), ledger: first, access: wrong), PeriodTransferStatus.Denied);
        }
    }

    [Fact]
    public void BothOriginalPersonalSessionsRightsAndWorkplacesRevalidatedBeforeAuthorizationAndReplay()
    {
        var f = new Fixture();
        var ledger = f.Both();
        var id = Id();
        var issued = f.Authorize(ledger, id).NewlyAuthorized!;
        var stored = ledger with { Authorization = issued, KnownIds = ledger.KnownIds.Add(id) };
        foreach (var wrong in new[] {
            f.Old with { PersonalSessionActive = false },
            f.Old with { MayConfirm = false },
            f.Old with { Signer = f.Old.Signer with { SessionId = Id() } },
            f.Old with { Signer = f.Old.Signer with { PermissionRevision = 8 } },
            f.Old with { Signer = f.Old.Signer with { Workplace = f.Old.Signer.Workplace with { BranchId = Id() } } },
            f.Old with { Signer = f.Old.Signer with { Workplace = f.Old.Signer.Workplace with { WorkplaceStamp = Digest("transfer and return") } } }
        })
        {
            NoGrant(f.Authorize(ledger, id, old: wrong), PeriodTransferStatus.Denied);
            NoGrant(f.Authorize(stored, id, old: wrong), PeriodTransferStatus.Denied);
        }
        var removed = f.New with { IsCaller = false, MayConfirm = false };
        NoGrant(f.Authorize(ledger, id, next: removed), PeriodTransferStatus.Denied);
        NoGrant(f.Authorize(stored, id, next: removed), PeriodTransferStatus.Denied);
        // A new login cannot replay the old person's historical approval.
        var first = ledger.Decisions.Single(d => d.Side == TransferSide.Original);
        NoVote(f.Decide(TransferSide.Original, first.Id, ledger: ledger,
            access: f.Old with { Signer = f.Old.Signer with { SessionId = Id() } }), PeriodTransferStatus.AlreadyDecided);
    }

    [Fact]
    public void ApprovalAndSealsCurrentApplicantRecipientPolicyAndNoActiveAttemptRequired()
    {
        var f = new Fixture();
        var ledger = f.Both();
        foreach (var stale in new[] {
            f.State with { OriginalApproved = false },
            f.State with { SuccessorApproved = false },
            f.State with { OriginalSealVerified = false },
            f.State with { SuccessorSealVerified = false },
            f.State with { ApplicantActive = false },
            f.State with { OriginalUnreceived = false },
            f.State with { SuccessorUnreceived = false },
            f.State with { NoActiveAttempt = false },
            f.State with { RecipientPolicySatisfied = false },
            f.State with { Basis = f.Basis with { CurrentApplicant = f.Basis.CurrentApplicant with { WorkplaceStamp = Digest("moved back again") } } },
            f.State with { Basis = f.Basis with { Original = f.Basis.Original with { PayloadKey = Digest("different") } } },
            f.State with { Basis = f.Basis with { Successor = f.Basis.Successor with { PayloadKey = Digest("different") } } },
            f.State with { Basis = f.Basis with { Successor = f.Basis.Successor with { ApprovalRequestId = Id() } } }
        })
        {
            NoVote(f.Decide(TransferSide.Original, Id(), current: stale), PeriodTransferStatus.Stale);
            NoGrant(f.Authorize(ledger, Id(), current: stale), PeriodTransferStatus.Stale);
        }
    }

    [Fact]
    public void RejectionIsAppendOnlyAndNoSecondDecisionChangesIt()
    {
        var f = new Fixture();
        var id = Id();
        var refusal = Fixture.Recorded(f.Empty, f.Decide(TransferSide.New, id, TransferVote.Reject));
        NoVote(f.Decide(TransferSide.Original, Id(), ledger: refusal), PeriodTransferStatus.Rejected);
        NoVote(f.Decide(TransferSide.New, id, TransferVote.Approve, refusal), PeriodTransferStatus.AlreadyDecided);
        NoVote(f.Decide(TransferSide.New, Id(), TransferVote.Approve, refusal), PeriodTransferStatus.AlreadyDecided);
        var repeat = f.Decide(TransferSide.New, id, TransferVote.Reject, refusal);
        Assert.Equal(PeriodTransferStatus.Replay, repeat.Status);
        Assert.Null(repeat.NewlyRecorded);
        NoGrant(f.Authorize(refusal, Id()), PeriodTransferStatus.Rejected);

        var first = Fixture.Recorded(f.Empty, f.Decide(TransferSide.Original, Id()));
        var rejected = Fixture.Recorded(first, f.Decide(TransferSide.New, Id(), TransferVote.Reject, first));
        NoGrant(f.Authorize(rejected, Id()), PeriodTransferStatus.Rejected);
    }

    [Fact]
    public void ReusedIdsCorruptJournalAndCompetingTicketCannotCreateAnotherGrant()
    {
        var f = new Fixture();
        var priorId = Id();
        var first = Fixture.Recorded(f.Empty, f.Decide(TransferSide.Original, priorId));
        NoVote(f.Decide(TransferSide.New, priorId, ledger: first), PeriodTransferStatus.AlreadyDecided);
        NoVote(f.Decide(TransferSide.New, Id(), ledger: first with { CompetingAuthorization = true }),
            PeriodTransferStatus.AlreadyDecided);
        var used = Id();
        NoVote(f.Decide(TransferSide.New, used, ledger: first with { KnownIds = first.KnownIds.Add(used) }),
            PeriodTransferStatus.AlreadyDecided);
        NoVote(f.Decide(TransferSide.New, f.Request.Id, ledger: first), PeriodTransferStatus.Invalid);
        NoVote(f.Decide(TransferSide.New, f.Basis.Original.Delivery.PeriodId, ledger: first), PeriodTransferStatus.Invalid);

        var both = f.Both();
        NoGrant(f.Authorize(both with { CompetingAuthorization = true }, Id()), PeriodTransferStatus.AlreadyDecided);
        NoGrant(f.Authorize(both, both.Decisions[0].Id), PeriodTransferStatus.AlreadyDecided);
        NoGrant(f.Authorize(both with { Decisions = [both.Decisions[0], both.Decisions[0]] }, Id()), PeriodTransferStatus.Invalid);
        NoGrant(f.Authorize(both with { KnownIds = ImmutableHashSet<Guid>.Empty }, Id()), PeriodTransferStatus.Invalid);
        NoGrant(f.Authorize(both with { Request = f.Request with { Id = Id() } }, Id()), PeriodTransferStatus.Invalid);
        var grant = f.Authorize(both, Id()).NewlyAuthorized!;
        var corrupt = both with { Authorization = grant with { NewDecisionId = Id() }, KnownIds = both.KnownIds.Add(grant.Id) };
        NoGrant(f.Authorize(corrupt, grant.Id), PeriodTransferStatus.Invalid);
    }

    [Fact]
    public void ChangingExactRecipientOrBasisCannotReuseAuthoritiesEvenWithSameBranchAndPeople()
    {
        var f = new Fixture();
        var first = Fixture.Recorded(f.Empty, f.Decide(TransferSide.Original, Id()));
        var other = f.Basis with {
            Original = f.Basis.Original with { Delivery = f.Basis.Original.Delivery with { Recipient = PeriodRecipient.Projects } },
            Successor = f.Basis.Successor with { Delivery = f.Basis.Successor.Delivery with { Recipient = PeriodRecipient.Projects } }
        };
        var wrong = f.New with { For = f.Request with { Basis = other } };
        NoVote(f.Decide(TransferSide.New, Id(), ledger: first, access: wrong), PeriodTransferStatus.Denied);
        NoGrant(f.Authorize(f.Both(), Id(), next: wrong with { IsCaller = false }), PeriodTransferStatus.Denied);
    }
}
