namespace CraftOS.Quality;

// Source-only fixture contract. Not registered in the production graph.
// Observations must eventually come from an already-authorized, current outer
// Quality operation. These values do not prove authorization or durable receipt
// existence. This reducer never reads, persists, sends or creates a task.
internal static class QualityCaseV1
{
    internal enum SourceKind { ManualInternal = 1, CompanyScopedFeedback = 2 }
    internal enum Category { WorkQuality = 1, Punctuality, Communication, Cleanliness, PriceValue, Other }
    // Historical contact preference only, never consent, legal basis or send authority.
    internal enum ContactMarker { Unknown = 1, NotRequested, Requested }
    internal enum Status { Open = 1, Assigned, Acknowledged, InProgress, Resolved, Closed }
    internal enum ActionKind { Open = 1, Assign, Acknowledge, Start, FollowUp, Resolve, Close, Reopen }
    internal enum ResolutionCode { Addressed = 1, NotSubstantiated, Duplicate, Withdrawn }
    internal enum ReopenCode { FollowUpNeeded = 1, NewInformation, ResolutionNotAccepted }
    internal enum Decision { Applied, Repeat, Conflict, Denied, Invalid }

    internal sealed record CaseKey(Guid TenantId, Guid CompanyId, Guid CustomerId, Guid CaseId)
    {
        public override string ToString() => nameof(CaseKey);
    }

    // Only opaque internal, already-bound references. No raw portal grant ID,
    // tenant-only review's inferred company, customer text or contact address.
    internal sealed record SourceRef(Guid TenantId, Guid CompanyId, Guid CustomerId, SourceKind Kind,
        Guid SourceInstanceId, Guid ReferenceId)
    {
        public override string ToString() => nameof(SourceRef);
    }

    // Pseudonymous internal account/membership IDs, not anonymous identifiers.
    internal sealed record MemberRef(Guid AccountId, Guid MembershipId)
    {
        public override string ToString() => nameof(MemberRef);
    }

    internal abstract record Payload
    {
        internal abstract ActionKind Kind { get; }
        public override string ToString() => nameof(Payload);
    }

    internal sealed record Open(SourceRef Source, Category Category, ContactMarker Contact) : Payload
    {
        internal override ActionKind Kind => ActionKind.Open;
        public override string ToString() => nameof(Open);
    }
    internal sealed record Assign(MemberRef Member, DateOnly Due) : Payload
    {
        internal override ActionKind Kind => ActionKind.Assign;
        public override string ToString() => nameof(Assign);
    }
    internal sealed record Acknowledge : Payload
    {
        internal override ActionKind Kind => ActionKind.Acknowledge;
        public override string ToString() => nameof(Acknowledge);
    }
    internal sealed record Start : Payload
    {
        internal override ActionKind Kind => ActionKind.Start;
        public override string ToString() => nameof(Start);
    }
    internal sealed record FollowUp(DateOnly Due) : Payload
    {
        internal override ActionKind Kind => ActionKind.FollowUp;
        public override string ToString() => nameof(FollowUp);
    }
    internal sealed record Resolve(ResolutionCode Resolution) : Payload
    {
        internal override ActionKind Kind => ActionKind.Resolve;
        public override string ToString() => nameof(Resolve);
    }
    internal sealed record Close : Payload
    {
        internal override ActionKind Kind => ActionKind.Close;
        public override string ToString() => nameof(Close);
    }
    internal sealed record Reopen(ReopenCode Reason) : Payload
    {
        internal override ActionKind Kind => ActionKind.Reopen;
        public override string ToString() => nameof(Reopen);
    }

    internal sealed record Command(CaseKey Scope, Guid RequestId, long ExpectedRevision, Payload Action)
    {
        public override string ToString() => nameof(Command);
    }

    // Revision is the CURRENT observation, not the command's expected prior
    // revision. Every replay needs a fresh matching observation as well.
    internal sealed record ActorObservation(CaseKey Scope, Guid RequestId, ActionKind Action,
        long Revision, MemberRef Actor, bool Active, bool Authorized)
    {
        public override string ToString() => nameof(ActorObservation);
    }
    internal sealed record TargetObservation(CaseKey Scope, Guid RequestId, ActionKind Action,
        long Revision, MemberRef Member, bool Active, bool Eligible)
    {
        public override string ToString() => nameof(TargetObservation);
    }
    internal sealed record SourceObservation(CaseKey Scope, Guid RequestId, ActionKind Action,
        long Revision, SourceRef Source, ContactMarker Contact, bool Available, bool Authorized)
    {
        public override string ToString() => nameof(SourceObservation);
    }

    internal sealed record CaseState(CaseKey Scope, SourceRef Source, Category Category, ContactMarker Contact,
        long Revision, Status Status, MemberRef? Assignee, DateOnly? Due, ResolutionCode? Resolution,
        DateTime ChangedAtUtc)
    {
        public override string ToString() => nameof(CaseState);
    }

    // Bind every receipt, including non-opening actions, to the immutable case
    // origin and classification. A matching case ID alone is not that evidence.
    internal sealed record CaseIdentity(CaseKey Scope, SourceRef Source, Category Category, ContactMarker Contact)
    {
        public override string ToString() => nameof(CaseIdentity);
    }

    // A proposed append-only receipt, not persistence. The caller must later
    // enforce unique request identity and protected history in its own transaction.
    internal sealed record Receipt(CaseIdentity Identity, Command Command, MemberRef Actor, long Revision,
        Status? Before, Status After, DateTime OccurredAtUtc)
    {
        public override string ToString() => nameof(Receipt);
    }
    internal sealed record Outcome(Decision Decision, CaseState? Next = null, Receipt? NewReceipt = null)
    {
        public override string ToString() => nameof(Outcome);
    }

    // Independent observations for a single synthetic read. The caller must establish
    // current coordinator access and assignee eligibility even at an unchanged case
    // revision. The read ID only correlates them. No command or receipt confers access.
    internal sealed record CoordinatorAccess(CaseIdentity Identity, long Revision, Guid ReadId,
        MemberRef Coordinator, bool Active, bool Authorized)
    {
        public override string ToString() => nameof(CoordinatorAccess);
    }

    internal enum Eligibility { Unknown, Eligible, Ineligible }
    internal sealed record AssigneeEligibility(CaseIdentity Identity, long Revision, Guid ReadId,
        MemberRef Member, Eligibility Current)
    {
        public override string ToString() => nameof(AssigneeEligibility);
    }

    // Only meaningful within the already authorized case scope. No source,
    // contact marker, employee identity, reason for withdrawal or proposed successor.
    internal sealed record HandoffNeeded(Guid CaseId, long Revision, DateOnly Due)
    {
        public override string ToString() => nameof(HandoffNeeded);
    }

    internal static HandoffNeeded? FindHandoff(CaseState? current, MemberRef? viewer, Guid readId,
        CoordinatorAccess? access, AssigneeEligibility? eligibility)
    {
        if (current is null || !ValidState(current) || !CanFollowUp(current.Status) ||
            current.Assignee is not { } assigned || current.Due is not { } due ||
            readId == Guid.Empty || viewer is null || !ValidMember(viewer) ||
            viewer.AccountId == assigned.AccountId || viewer.MembershipId == assigned.MembershipId ||
            access is not { Active: true, Authorized: true } || access.Coordinator != viewer ||
            access.ReadId != readId || access.Revision != current.Revision || access.Identity != IdentityOf(current) ||
            eligibility is not { Current: Eligibility.Ineligible } || eligibility.Member != assigned ||
            eligibility.ReadId != readId || eligibility.Revision != current.Revision || eligibility.Identity != access.Identity)
            return null;

        return new(current.Scope.CaseId, current.Revision, due);
    }

    internal static Outcome Apply(CaseState? current, Command? command, ActorObservation? actor,
        DateTime atUtc, SourceObservation? source = null, TargetObservation? target = null, Receipt? previous = null)
    {
        if (command is null || !ValidCommand(command) || !ExactUtc(atUtc))
            return new(Decision.Invalid);
        if (current != null && current.Scope != command.Scope)
            return new(Decision.Denied);
        var revision = current?.Revision ?? 0;
        if (actor is null || !actor.Active || !actor.Authorized || !ValidMember(actor.Actor) ||
            !Matches(command, revision, actor.Scope, actor.RequestId, actor.Action, actor.Revision))
            return new(Decision.Denied);
        if (current != null && (!ValidState(current) || atUtc.Ticks < current.ChangedAtUtc.Ticks))
            return new(Decision.Invalid);

        if (command.Action is Open opening)
        {
            if (target != null) return new(Decision.Invalid);
            if (source is null || !source.Available || !source.Authorized ||
                !Matches(command, revision, source.Scope, source.RequestId, source.Action, source.Revision) ||
                source.Source != opening.Source || source.Contact != opening.Contact)
                return new(Decision.Denied);
        }
        else if (command.Action is Assign assigning)
        {
            if (source != null) return new(Decision.Invalid);
            if (target is null || !target.Active || !target.Eligible ||
                !Matches(command, revision, target.Scope, target.RequestId, target.Action, target.Revision) ||
                target.Member != assigning.Member)
                return new(Decision.Denied);
        }
        else if (source != null || target != null)
            return new(Decision.Invalid);

        if (RequiresAssignee(command.Action) && current?.Assignee != actor.Actor)
            return new(Decision.Denied);

        // A replay never returns a prior state or receipt. Check current scope,
        // exact action and relevant active member before examining prior data.
        if (previous != null)
        {
            if (current == null) return new(Decision.Invalid);
            if (previous.Identity != IdentityOf(current)) return new(Decision.Denied);
            if (previous.Command is not { } recorded || recorded.Scope != command.Scope ||
                recorded.RequestId != command.RequestId || previous.Actor != actor.Actor)
                return new(Decision.Denied);
            if (!ValidReceipt(previous, current))
                return new(Decision.Invalid);
            // Even after reopening and reassignment to the same current eligible
            // member, an authorized old exact request is only a neutral repeat:
            // it does not apply the old transition to the new case cycle.
            return new(recorded == command ? Decision.Repeat : Decision.Conflict);
        }

        if (command.ExpectedRevision != revision || revision == long.MaxValue)
            return new(Decision.Conflict);
        var nextRevision = revision + 1;
        CaseState? next;
        if (current == null)
        {
            next = command.Action is Open open
                ? new(command.Scope, open.Source, open.Category, open.Contact, nextRevision,
                    Status.Open, null, null, null, atUtc)
                : null;
        }
        else
        {
            next = command.Action switch
            {
                Assign a when current.Status == Status.Open =>
                    current with { Status = Status.Assigned, Assignee = a.Member, Due = a.Due },
                Acknowledge when current.Status == Status.Assigned =>
                    current with { Status = Status.Acknowledged },
                Start when current.Status == Status.Acknowledged =>
                    current with { Status = Status.InProgress },
                FollowUp f when CanFollowUp(current.Status) && current.Due != f.Due =>
                    current with { Due = f.Due },
                Resolve r when current.Status == Status.InProgress =>
                    current with { Status = Status.Resolved, Resolution = r.Resolution },
                Close when current.Status == Status.Resolved =>
                    current with { Status = Status.Closed },
                Reopen when current.Status == Status.Closed =>
                    current with { Status = Status.Open, Assignee = null, Due = null, Resolution = null },
                _ => null
            };
            if (next != null) next = next with { Revision = nextRevision, ChangedAtUtc = atUtc };
        }

        if (next == null) return new(Decision.Conflict);
        return new(Decision.Applied, next, new(IdentityOf(next), command, actor.Actor, nextRevision,
            current?.Status, next.Status, atUtc));
    }

    private static CaseIdentity IdentityOf(CaseState state) =>
        new(state.Scope, state.Source, state.Category, state.Contact);

    private static bool ValidKey(CaseKey? key) => key != null && key.TenantId != Guid.Empty &&
        key.CompanyId != Guid.Empty && key.CustomerId != Guid.Empty && key.CaseId != Guid.Empty;

    private static bool ValidSource(SourceRef? source, CaseKey key) => source != null &&
        source.TenantId == key.TenantId && source.CompanyId == key.CompanyId && source.CustomerId == key.CustomerId &&
        (source.Kind is SourceKind.ManualInternal or SourceKind.CompanyScopedFeedback) &&
        source.SourceInstanceId != Guid.Empty && source.ReferenceId != Guid.Empty;

    private static bool ValidMember(MemberRef? member) => member != null &&
        member.AccountId != Guid.Empty && member.MembershipId != Guid.Empty;

    private static bool ValidCategory(Category category) =>
        category is Category.WorkQuality or Category.Punctuality or Category.Communication or
            Category.Cleanliness or Category.PriceValue or Category.Other;

    private static bool ValidContact(ContactMarker contact) =>
        contact is ContactMarker.Unknown or ContactMarker.NotRequested or ContactMarker.Requested;

    private static bool ValidResolution(ResolutionCode? reason) =>
        reason is ResolutionCode.Addressed or ResolutionCode.NotSubstantiated or
            ResolutionCode.Duplicate or ResolutionCode.Withdrawn;

    private static bool ValidReopen(ReopenCode reason) =>
        reason is ReopenCode.FollowUpNeeded or ReopenCode.NewInformation or ReopenCode.ResolutionNotAccepted;

    private static bool ValidDue(DateOnly? due) =>
        due is { } date && date != DateOnly.MinValue && date != DateOnly.MaxValue;

    private static bool ExactUtc(DateTime time) => time.Kind == DateTimeKind.Utc &&
        time.Ticks != DateTime.MinValue.Ticks && time.Ticks != DateTime.MaxValue.Ticks;

    private static bool ValidCommand(Command? command)
    {
        if (command is null || !ValidKey(command.Scope) || command.RequestId == Guid.Empty ||
            command.ExpectedRevision < 0) return false;
        if (command.Action is Open open)
            return command.ExpectedRevision == 0 && ValidSource(open.Source, command.Scope) &&
                ValidCategory(open.Category) && ValidContact(open.Contact);
        if (command.ExpectedRevision == 0) return false;
        return command.Action switch
        {
            Assign a => ValidMember(a.Member) && ValidDue(a.Due),
            Acknowledge or Start or Close => true,
            FollowUp f => ValidDue(f.Due),
            Resolve r => ValidResolution(r.Resolution),
            Reopen r => ValidReopen(r.Reason),
            _ => false
        };
    }

    private static bool ValidState(CaseState state)
    {
        if (!ValidKey(state.Scope) || !ValidSource(state.Source, state.Scope) ||
            !ValidCategory(state.Category) || !ValidContact(state.Contact) ||
            state.Revision <= 0 || !ExactUtc(state.ChangedAtUtc)) return false;
        return state.Status switch
        {
            Status.Open => state.Assignee is null && state.Due is null && state.Resolution is null,
            Status.Assigned or Status.Acknowledged or Status.InProgress =>
                ValidMember(state.Assignee) && ValidDue(state.Due) && state.Resolution is null,
            Status.Resolved or Status.Closed =>
                ValidMember(state.Assignee) && ValidDue(state.Due) && ValidResolution(state.Resolution),
            _ => false
        };
    }

    private static bool Matches(Command command, long currentRevision, CaseKey observedScope,
        Guid requestId, ActionKind action, long observedRevision) =>
        observedScope == command.Scope && requestId == command.RequestId && action == command.Action.Kind &&
        observedRevision == currentRevision;

    private static bool RequiresAssignee(Payload action) =>
        action is Acknowledge or Start or FollowUp or Resolve;

    private static bool CanFollowUp(Status status) =>
        status is Status.Assigned or Status.Acknowledged or Status.InProgress;

    private static bool ValidEdge(Status? before, Status after, Payload action) => action switch
    {
        Open => before is null && after == Status.Open,
        Assign => before == Status.Open && after == Status.Assigned,
        Acknowledge => before == Status.Assigned && after == Status.Acknowledged,
        Start => before == Status.Acknowledged && after == Status.InProgress,
        FollowUp => before is { } from && CanFollowUp(from) && after == from,
        Resolve => before == Status.InProgress && after == Status.Resolved,
        Close => before == Status.Resolved && after == Status.Closed,
        Reopen => before == Status.Closed && after == Status.Open,
        _ => false
    };

    private static bool ValidReceipt(Receipt receipt, CaseState current)
    {
        var recorded = receipt.Command;
        if (receipt.Identity != IdentityOf(current) || !ValidCommand(recorded) ||
            !ValidMember(receipt.Actor) || receipt.Revision <= 0 ||
            receipt.Revision > current.Revision || recorded.ExpectedRevision != receipt.Revision - 1 ||
            !ExactUtc(receipt.OccurredAtUtc) || receipt.OccurredAtUtc.Ticks > current.ChangedAtUtc.Ticks ||
            !ValidEdge(receipt.Before, receipt.After, recorded.Action))
            return false;
        if (recorded.Action is Open opened &&
            (opened.Source != current.Source || opened.Category != current.Category || opened.Contact != current.Contact))
            return false;
        if (receipt.Revision != current.Revision) return true;
        if (receipt.After != current.Status || receipt.OccurredAtUtc.Ticks != current.ChangedAtUtc.Ticks)
            return false;
        if (RequiresAssignee(recorded.Action) && receipt.Actor != current.Assignee)
            return false;
        return recorded.Action switch
        {
            Assign a => a.Member == current.Assignee && a.Due == current.Due,
            FollowUp f => f.Due == current.Due,
            Resolve r => r.Resolution == current.Resolution,
            _ => true
        };
    }
}
