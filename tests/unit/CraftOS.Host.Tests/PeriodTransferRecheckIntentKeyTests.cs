using System.Collections.Immutable;
using System.Globalization;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PeriodTransferRecheckIntentKeyTests
{
    private static Guid Id() => Guid.NewGuid();
    private static string Digest(char c) => new(c,64);
    private static readonly DateTime Now = new(2026,12,23,12,0,0,DateTimeKind.Utc);
    private const string PriorWitness = "Synthetic-old_VoteWitness";
    private const string ActorWitness = "Synthetic-current_RecheckWitness";

    private sealed class Fixture
    {
        internal readonly PeriodTransferRequest Request;
        internal readonly PeriodTransferDecision Prior;
        internal readonly TransferVoteProofKey PriorKey;
        internal readonly TransferProofRecheckAccess Access;
        internal readonly Guid Intent = Id();
        internal readonly HashSet<Guid> Known;
        internal PeriodTransferJournal Journal => new(Request,[Prior],null,Known.ToImmutableHashSet(),false);

        internal Fixture(PeriodRecipient recipient = PeriodRecipient.Payroll, TransferSide priorSide = TransferSide.Original)
        {
            var tenant = Id(); var company = Id(); var original = Id(); var next = Id();
            var old = new PeriodDelivery(tenant,company,Id(),recipient,original,Id(),Id(),Id(),
                "2026-11",1,null,Digest('A'));
            var newer = old with { PeriodId=Id(),BranchId=next,Version=2,PreviousId=old.PeriodId,SourceKey=Digest('B') };
            var basis = new PeriodTransferBasis(new(old,old.PeriodId,1,Digest('C'),Id()),
                new(newer,old.PeriodId,1,Digest('D'),Id()),
                new(tenant,company,next,old.ApplicantId,old.ApplicantMembershipId,old.EmployeeId,Digest('E')),null);
            Request = new(Id(),basis,Now);
            var priorBranch = priorSide == TransferSide.Original ? original : next;
            var oldHead = new TransferVoteWorkplaceHead(tenant,company,Id(),Id(),priorBranch,Id(),3,true);
            var oldWorkplace = new TransferWorkplace(tenant,company,priorBranch,Id(),oldHead.MembershipId!.Value,
                oldHead.EmployeeId,oldHead.Stamp()!);
            Prior = new(Id(),Request,priorSide,new(oldWorkplace,Id(),4),TransferVote.Approve,Now.AddTicks(10));
            PriorKey = Assert.IsType<TransferVoteProofKey>(PeriodTransferVoteProofKey.Bind(Prior,oldHead,true,
                PriorWitness,Now.AddSeconds(1)));
            var currentSide = priorSide == TransferSide.Original ? TransferSide.New : TransferSide.Original;
            var currentBranch = currentSide == TransferSide.Original ? original : next;
            var head = new TransferVoteWorkplaceHead(tenant,company,Id(),Id(),currentBranch,Id(),7,true);
            var place = new TransferWorkplace(tenant,company,currentBranch,Id(),head.MembershipId!.Value,
                head.EmployeeId,head.Stamp()!);
            Access = new(Request,currentSide,new(place,Id(),9),true,true,true,head,true);
            Known = [Request.Id,Prior.Id];
        }

        internal TransferRecheckIntentPurpose? Prepare(TransferProofRecheckState state = TransferProofRecheckState.Pending,
            TransferProofRecheckAccess? access = null, TransferVoteProofKey? priorKey = null,
            PeriodTransferDecision? prior = null, Guid? id = null, DateTime? now = null, PeriodTransferJournal? journal = null) =>
            PeriodTransferRecheckIntentKey.Prepare(id ?? Intent,prior ?? Prior,priorKey ?? PriorKey,state,journal ?? Journal,
                access ?? Access,now ?? Now.AddSeconds(2));

        internal TransferRecheckIntentKey Key(string witness = ActorWitness) =>
            Assert.IsType<TransferRecheckIntentKey>(PeriodTransferRecheckIntentKey.Bind(Intent,Prior,PriorKey,
                TransferProofRecheckState.Pending,Journal,Access,witness,Now.AddSeconds(2)));

        internal TransferProofRecheckReplay Replay(TransferRecheckIntentKey key, TransferProofRecheckState state,
            TransferProofRecheckAccess? access = null,bool exactSession = true,PeriodTransferJournal? journal = null) =>
            PeriodTransferRecheckIntentKey.Replay(key,Prior,PriorKey,state,journal ?? Journal,access ?? Access,
                exactSession,Now.AddSeconds(3));
    }

    [Theory]
    [InlineData(1,1)]
    [InlineData(2,2)]
    public void OneExactPriorVoteAndOppositeCurrentActorAreBoundWithoutAuthority(int recipient,int side)
    {
        var f = new Fixture((PeriodRecipient)recipient,(TransferSide)side);
        var key = f.Key();
        var p = key.Purpose;
        Assert.False(key.CountsForAuthorization);
        Assert.Equal(f.Prior.Id,p.PriorVoteId);
        Assert.Equal(f.Prior.Side,p.PriorSide);
        Assert.Equal(f.Access.Side,p.ActorSide);
        Assert.Equal(f.Intent,p.IntentId);
        Assert.Equal(f.PriorKey.ProtectedWitnessKey,p.PriorWitnessKey);
        Assert.Equal(PeriodTransferVoteProofKey.PurposeKey(f.PriorKey.Purpose),p.PriorPurposeKey);
        Assert.Equal(f.Access.Head!.Revision,p.ActorWorkplaceRevision);
        Assert.Equal(f.Access.Head!.TeamId,p.ActorTeamId);
        Assert.Equal(f.Access.Signer.PermissionRevision,p.ActorPermissionRevision);
        Assert.DoesNotContain(PriorWitness,key.ToString(),StringComparison.Ordinal);
        Assert.DoesNotContain(ActorWitness,key.ToString(),StringComparison.Ordinal);
        Assert.DoesNotContain(f.Prior.Signer.SessionId.ToString("D"),key.ToString(),StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(f.Access.Signer.SessionId.ToString("D"),key.ToString(),StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(p.PriorPurposeKey,PeriodTransferRecheckIntentKey.PurposeKey(p));
        Assert.NotEqual(key.ActorProtectedWitnessKey,f.Key(ActorWitness+"1").ActorProtectedWitnessKey);
        Assert.Equal(key.Purpose,f.Key(ActorWitness+"1").Purpose);
        Assert.Null(PeriodTransferRecheckIntentKey.Bind(f.Intent,f.Prior,f.PriorKey,
            TransferProofRecheckState.Pending,f.Journal,f.Access,PriorWitness,Now.AddSeconds(2)));
        var culture=CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("tr-TR");
            Assert.Equal(key,f.Key());
            Assert.Equal(PeriodTransferRecheckIntentKey.PurposeKey(p),
                PeriodTransferRecheckIntentKey.PurposeKey(f.Key().Purpose));
        }
        finally { CultureInfo.CurrentCulture=culture; }
    }

    [Fact]
    public void CannotMintForUnknownConfirmedBusyOrWithoutExactCurrentOppositeAuthority()
    {
        var f=new Fixture();
        foreach(var state in new[] { TransferProofRecheckState.Indeterminate,TransferProofRecheckState.Confirmed,
            TransferProofRecheckState.Busy,(TransferProofRecheckState)99 })
            Assert.Null(f.Prepare(state));
        foreach(var access in new[]
        {
            f.Access with { IsCaller=false }, f.Access with { PersonalSessionActive=false },
            f.Access with { MayRecheck=false }, f.Access with { AuthoritativeUnique=false },
            f.Access with { Signer=f.Access.Signer with { SessionId=f.Prior.Signer.SessionId } },
            f.Access with { Side=f.Prior.Side }, f.Access with { Head=null },
            f.Access with { For=f.Request with { Id=Id() } },
            f.Access with { Head=f.Access.Head! with { Revision=f.Access.Head!.Revision-1 } },
            f.Access with { Head=f.Access.Head! with { Active=false } },
            f.Access with { Head=f.Access.Head! with { CompanyId=Id() } },
            f.Access with { Signer=f.Access.Signer with { Workplace=f.Access.Signer.Workplace with
                { AccountId=f.Prior.Signer.Workplace.AccountId } } },
            f.Access with { Signer=f.Access.Signer with { Workplace=f.Request.Basis.CurrentApplicant } }
        })
            Assert.Null(f.Prepare(access:access));
        f.Known.Remove(f.Prior.Id);
        Assert.Null(f.Prepare());
        f.Known.Add(f.Prior.Id);
        Assert.Null(f.Prepare(id:f.Prior.Id));
        Assert.Null(f.Prepare(id:f.Request.Id));
        Assert.Null(f.Prepare(id:f.Request.Basis.Original.Delivery.PeriodId));
        Assert.Null(f.Prepare(now:Now));
        Assert.Null(f.Prepare(priorKey:f.PriorKey with { ProtectedWitnessKey="invalid" }));
        Assert.Null(f.Prepare(prior:f.Prior with { Vote=TransferVote.Reject }));
        Assert.Null(f.Prepare(prior:f.Prior with { DecidedAt=f.Prior.DecidedAt.AddTicks(1) }));
        Assert.Null(f.Prepare(priorKey:f.PriorKey with { Purpose=f.PriorKey.Purpose with { BasisKey=Digest('F') } }));
        Assert.Null(f.Prepare(priorKey:f.PriorKey with { Purpose=f.PriorKey.Purpose with { WorkplaceRevision=1 } }));
    }

    [Fact]
    public void ExactPriorMustBelongToActualNonterminalCommittedJournal()
    {
        var f=new Fixture();
        var reserved=f.Journal with { Decisions=[] };
        Assert.Null(f.Prepare(journal:reserved)); // ID reservation is not a committed vote
        Assert.Null(f.Prepare(journal:f.Journal with { Decisions=[f.Prior with
            { DecidedAt=f.Prior.DecidedAt.AddTicks(1) }] }));
        Assert.Null(f.Prepare(journal:f.Journal with { CompetingAuthorization=true }));
        Assert.Null(PeriodTransferRecheckIntentKey.Prepare(f.Intent,f.Prior,f.PriorKey,
            TransferProofRecheckState.Pending,null,f.Access,Now.AddSeconds(2)));

        // A structurally valid terminal authorization is not a pending
        // proof recheck candidate, even if a caller claims Pending.
        var second=new PeriodTransferDecision(Id(),f.Request,f.Access.Side,f.Access.Signer,
            TransferVote.Approve,Now.AddTicks(20));
        var authorized=new PeriodTransferAuthorization(Id(),f.Request,f.Prior.Id,second.Id,Now.AddTicks(30));
        var terminal=f.Journal with { Decisions=[f.Prior,second],Authorization=authorized,
            KnownIds=f.Journal.KnownIds.Add(second.Id).Add(authorized.Id) };
        Assert.True(PeriodResponsibilityTransfer.ValidHistoricalJournal(f.Request,terminal,Now.AddSeconds(2)));
        Assert.Null(f.Prepare(journal:terminal));
        var key=f.Key();
        f.Known.Add(f.Intent);
        Assert.Equal(TransferProofRecheckReplay.Denied,f.Replay(key,TransferProofRecheckState.Confirmed,
            journal:terminal with { KnownIds=terminal.KnownIds.Add(f.Intent) }));
        Assert.Equal(TransferProofRecheckReplay.Denied,f.Replay(key,TransferProofRecheckState.Pending,
            journal:f.Journal with { Decisions=[] }));
    }

    [Fact]
    public void ReplayNeverMintsAnotherIntentOrUsesAnotherActualActorSession()
    {
        var f=new Fixture();
        var key=f.Key();
        f.Known.Add(f.Intent);
        Assert.Null(f.Prepare()); // reserved ID cannot mint again
        Assert.Equal(TransferProofRecheckReplay.Pending,f.Replay(key,TransferProofRecheckState.Pending));
        Assert.Equal(TransferProofRecheckReplay.Busy,f.Replay(key,TransferProofRecheckState.Busy));
        Assert.Equal(TransferProofRecheckReplay.AlreadyConfirmed,f.Replay(key,TransferProofRecheckState.Confirmed));
        Assert.Equal(TransferProofRecheckReplay.Denied,f.Replay(key,TransferProofRecheckState.Indeterminate));
        Assert.Equal(TransferProofRecheckReplay.Denied,f.Replay(key,TransferProofRecheckState.Pending,exactSession:false));
        Assert.Equal(TransferProofRecheckReplay.Denied,f.Replay(key,TransferProofRecheckState.Pending,
            f.Access with { Signer=f.Access.Signer with { SessionId=Id() } },exactSession:false));
        Assert.Equal(TransferProofRecheckReplay.Denied,f.Replay(key,TransferProofRecheckState.Pending,
            f.Access with { Signer=f.Access.Signer with { PermissionRevision=f.Access.Signer.PermissionRevision+1 } }));
        Assert.Equal(TransferProofRecheckReplay.Denied,f.Replay(key,TransferProofRecheckState.Pending,
            f.Access with { MayRecheck=false }));
        Assert.Equal(TransferProofRecheckReplay.Denied,f.Replay(key with { ActorProtectedWitnessKey=key.Purpose.PriorWitnessKey },
            TransferProofRecheckState.Pending));
        Assert.False(key.CountsForAuthorization);
    }

    [Fact]
    public void CanonicalPurposeBindsPriorProofAndCurrentActorFields()
    {
        var p=new Fixture().Key().Purpose;
        var hash=PeriodTransferRecheckIntentKey.PurposeKey(p);
        Assert.NotNull(hash);
        foreach(var other in new[]
        {
            p with { TenantId=Id() },p with { CompanyId=Id() },p with { RequestId=Id() },
            p with { Recipient=PeriodRecipient.Projects },p with { IntentId=Id() },p with { PriorVoteId=Id() },
            p with { PriorSide=TransferSide.New,ActorSide=TransferSide.Original },
            p with { PriorAccountId=Id() },p with { PriorMembershipId=Id() },p with { PriorEmployeeId=Id() },
            p with { PriorBranchId=Id() },p with { PriorPurposeKey=Digest('F') },p with { PriorWitnessKey=Digest('F') },
            p with { BasisKey=Digest('F') },p with { ActorAccountId=Id() },p with { ActorMembershipId=Id() },
            p with { ActorEmployeeId=Id() },p with { ActorBranchId=Id() },p with { ActorTeamId=null },
            p with { ActorWorkplaceRevision=p.ActorWorkplaceRevision+1 },p with { ActorWorkplaceKey=Digest('F') },
            p with { ActorPermissionRevision=p.ActorPermissionRevision+1 },p with { RequestedAtUtcTicks=p.RequestedAtUtcTicks+1 }
        })
        {
            Assert.NotNull(PeriodTransferRecheckIntentKey.PurposeKey(other));
            Assert.NotEqual(hash,PeriodTransferRecheckIntentKey.PurposeKey(other));
        }
        Assert.Null(PeriodTransferRecheckIntentKey.PurposeKey(p with { ActorSide=p.PriorSide }));
        Assert.Null(PeriodTransferRecheckIntentKey.PurposeKey(p with { ActorAccountId=p.PriorAccountId }));
        Assert.Null(PeriodTransferRecheckIntentKey.PurposeKey(p with { ActorWorkplaceRevision=0 }));
        Assert.Null(PeriodTransferRecheckIntentKey.PurposeKey(p with { PriorWitnessKey="invalid" }));
    }
}
