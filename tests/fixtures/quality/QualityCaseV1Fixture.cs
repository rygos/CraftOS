using static CraftOS.Quality.QualityCaseV1;

namespace CraftOS.Quality.Fixtures;

// Compiled only by a separately reviewed, package-free scratch harness.
// Fixed test names and result markers; no real records, payload or logs.
internal static class QualityCaseV1Fixture
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly CaseKey Scope = new(Id(1), Id(2), Id(3), Id(4));
    private static readonly MemberRef Coordinator = new(Id(5), Id(6));
    private static readonly MemberRef Assignee = new(Id(7), Id(8));
    private static readonly MemberRef Alternate = new(Id(9), Id(10));
    private static readonly DateOnly Due = new(2026, 2, 1);
    private static readonly DateTime At = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234567);

    private sealed record UnknownAction : Payload
    {
        internal override ActionKind Kind => (ActionKind)99;
        public override string ToString() => nameof(UnknownAction);
    }

    private static SourceRef Source(CaseKey scope) =>
        new(scope.TenantId, scope.CompanyId, scope.CustomerId, SourceKind.CompanyScopedFeedback, Id(11), Id(12));

    private static Command Cmd(CaseState? current, Payload payload, int request, CaseKey? key = null) =>
        new(key ?? current?.Scope ?? Scope, Id(request), current?.Revision ?? 0, payload);

    private static Command Opening(CaseKey? key = null)
    {
        var scope = key ?? Scope;
        return Cmd(null, new Open(Source(scope), Category.WorkQuality, ContactMarker.Requested), 100, scope);
    }

    private static ActorObservation Observe(CaseState? current, Command command, MemberRef actor) =>
        new(command.Scope, command.RequestId, command.Action.Kind, current?.Revision ?? 0, actor, true, true);

    private static SourceObservation SourceAccess(CaseState? current, Command command)
    {
        var open = (Open)command.Action;
        return new(command.Scope, command.RequestId, ActionKind.Open, current?.Revision ?? 0,
            open.Source, open.Contact, true, true);
    }

    private static TargetObservation TargetAccess(CaseState? current, Command command)
    {
        var assign = (Assign)command.Action;
        return new(command.Scope, command.RequestId, ActionKind.Assign, current?.Revision ?? 0,
            assign.Member, true, true);
    }

    private static Outcome Run(CaseState? current, Command command, MemberRef actor, Receipt? previous = null,
        DateTime? time = null) =>
        Apply(current, command, Observe(current, command, actor), time ?? At,
            source: command.Action is Open ? SourceAccess(current, command) : null,
            target: command.Action is Assign ? TargetAccess(current, command) : null, previous: previous);

    private static void Need(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Fixture assertion failed.");
    }

    private static void Neutral(Outcome outcome, Decision expected)
    {
        Need(outcome.Decision == expected && outcome.Next is null && outcome.NewReceipt is null);
    }

    private static (CaseState State, Receipt Receipt) Applied(Outcome outcome)
    {
        if (outcome.Decision != Decision.Applied || outcome.Next is null || outcome.NewReceipt is null)
            throw new InvalidOperationException("Expected an applied fixture.");
        return (outcome.Next, outcome.NewReceipt);
    }

    private static CaseState Opened(CaseKey? key = null) => Applied(Run(null, Opening(key), Coordinator)).State;

    private static (CaseState State, Receipt Receipt, Command Command) Assigned()
    {
        var open = Opened();
        var command = Cmd(open, new Assign(Assignee, Due), 101);
        var result = Applied(Run(open, command, Coordinator));
        return (result.State, result.Receipt, command);
    }

    private static CaseState Step(CaseState current, Payload payload, MemberRef actor, int request) =>
        Applied(Run(current, Cmd(current, payload, request), actor)).State;

    private static CaseState Acknowledged() => Step(Assigned().State, new Acknowledge(), Assignee, 102);
    private static CaseState Working() => Step(Acknowledged(), new Start(), Assignee, 103);
    private static CaseState Resolved() => Step(Working(), new Resolve(ResolutionCode.Addressed), Assignee, 104);
    private static CaseState Closed() => Step(Resolved(), new Close(), Coordinator, 105);

    private static void FullLifecyclePreservesNeutralMarkerAndPriorHistory()
    {
        var open = Applied(Run(null, Opening(), Coordinator));
        Need(open.State.Status == Status.Open && open.State.Revision == 1 && open.State.Assignee is null &&
            open.State.Due is null && open.State.Resolution is null && open.Receipt.Before is null &&
            open.Receipt.After == Status.Open && open.Receipt.OccurredAtUtc == At);
        var assigned = Applied(Run(open.State, Cmd(open.State, new Assign(Assignee, Due), 101), Coordinator));
        Need(assigned.State.Status == Status.Assigned && assigned.State.Assignee == Assignee &&
            assigned.State.Due == Due && assigned.Receipt.Before == Status.Open && assigned.Receipt.Revision == 2 &&
            assigned.Receipt.Identity == open.Receipt.Identity);
        var ack = Step(assigned.State, new Acknowledge(), Assignee, 102);
        var work = Step(ack, new Start(), Assignee, 103);
        var follow = Step(work, new FollowUp(Due.AddDays(1)), Assignee, 104);
        Need(ack.Status == Status.Acknowledged && work.Status == Status.InProgress &&
            follow.Status == Status.InProgress && follow.Due == Due.AddDays(1) && follow.Revision == 5);
        var resolution = Step(follow, new Resolve(ResolutionCode.Withdrawn), Assignee, 105);
        Need(resolution.Status == Status.Resolved && resolution.Resolution == ResolutionCode.Withdrawn &&
            resolution.Assignee == Assignee);
        var close = Applied(Run(resolution, Cmd(resolution, new Close(), 106), Coordinator));
        Need(close.State.Status == Status.Closed && close.State.Revision == 7 &&
            close.Receipt.Before == Status.Resolved && close.Receipt.After == Status.Closed);
        var reopen = Applied(Run(close.State, Cmd(close.State, new Reopen(ReopenCode.FollowUpNeeded), 107), Coordinator));
        Need(reopen.State.Status == Status.Open && reopen.State.Revision == 8 &&
            reopen.State.Source == open.State.Source && reopen.State.Category == Category.WorkQuality &&
            reopen.State.Contact == ContactMarker.Requested &&
            reopen.State.Assignee is null && reopen.State.Due is null && reopen.State.Resolution is null);
        Need(close.State.Status == Status.Closed && close.State.Assignee == Assignee &&
            close.State.Resolution == ResolutionCode.Withdrawn && close.Receipt.Revision == 7 &&
            assigned.State.Due == Due && assigned.Receipt.Command.Action == new Assign(Assignee, Due));
        var again = Step(reopen.State, new Assign(Alternate, Due), Coordinator, 108);
        Need(again.Status == Status.Assigned && again.Assignee == Alternate);
    }

    private static void ScopeAndSourceBindingMustBeCompleteAndExact()
    {
        foreach (var missing in new[]
        {
            Scope with { TenantId = Guid.Empty }, Scope with { CompanyId = Guid.Empty },
            Scope with { CustomerId = Guid.Empty }, Scope with { CaseId = Guid.Empty }
        })
            Neutral(Run(null, Opening(missing), Coordinator), Decision.Invalid);
        var original = Opening();
        var payload = (Open)original.Action;
        foreach (var mismatch in new[]
        {
            payload.Source with { TenantId = Id(20) }, payload.Source with { CompanyId = Id(20) },
            payload.Source with { CustomerId = Id(20) }, payload.Source with { CompanyId = Guid.Empty },
            payload.Source with { SourceInstanceId = Guid.Empty }, payload.Source with { ReferenceId = Guid.Empty },
            payload.Source with { Kind = (SourceKind)0 }, payload.Source with { Kind = (SourceKind)99 }
        })
            Neutral(Run(null, original with { Action = payload with { Source = mismatch } }, Coordinator), Decision.Invalid);
        Neutral(Run(null, original with { RequestId = Guid.Empty }, Coordinator), Decision.Invalid);
        Neutral(Run(null, original with { ExpectedRevision = -1 }, Coordinator), Decision.Invalid);
        Neutral(Run(null, original with { ExpectedRevision = 1 }, Coordinator), Decision.Invalid);
    }

    private static void OpeningNeedsExactCurrentAuthorizedSourceObservation()
    {
        var command = Opening();
        var actor = Observe(null, command, Coordinator);
        var source = SourceAccess(null, command);
        Neutral(Apply(null, command, actor, At), Decision.Denied);
        foreach (var bad in new[]
        {
            source with { Scope = Scope with { TenantId = Id(20) } },
            source with { Scope = Scope with { CompanyId = Id(20) } },
            source with { Scope = Scope with { CustomerId = Id(20) } },
            source with { Scope = Scope with { CaseId = Id(20) } },
            source with { RequestId = Id(20) }, source with { Action = ActionKind.Assign },
            source with { Revision = 1 }, source with { Source = source.Source with { ReferenceId = Id(20) } },
            source with { Contact = ContactMarker.NotRequested }, source with { Available = false },
            source with { Authorized = false }
        })
            Neutral(Apply(null, command, actor, At, source: bad), Decision.Denied);
        var manual = command with { Action = new Open(Source(Scope) with { Kind = SourceKind.ManualInternal },
            Category.Other, ContactMarker.Unknown) };
        Need(Applied(Run(null, manual, Coordinator)).State.Source.Kind == SourceKind.ManualInternal);
    }

    private static void ActorObservationBindsCurrentScopeRequestActionAndRevision()
    {
        var open = Opened();
        var command = Cmd(open, new Assign(Assignee, Due), 101);
        var actor = Observe(open, command, Coordinator);
        var target = TargetAccess(open, command);
        Neutral(Apply(open, command, null, At, target: target), Decision.Denied);
        foreach (var bad in new[]
        {
            actor with { Scope = Scope with { TenantId = Id(20) } },
            actor with { Scope = Scope with { CompanyId = Id(20) } },
            actor with { Scope = Scope with { CustomerId = Id(20) } },
            actor with { Scope = Scope with { CaseId = Id(20) } },
            actor with { RequestId = Id(20) }, actor with { Action = ActionKind.Close },
            actor with { Revision = 0 }, actor with { Revision = 2 },
            actor with { Actor = Coordinator with { AccountId = Guid.Empty } },
            actor with { Actor = Coordinator with { MembershipId = Guid.Empty } },
            actor with { Active = false }, actor with { Authorized = false }
        })
            Neutral(Apply(open, command, bad, At, target: target), Decision.Denied);
    }

    private static void AssignmentNeedsExactEligibleTargetAndBoundedDueDate()
    {
        var open = Opened();
        var command = Cmd(open, new Assign(Assignee, Due), 101);
        var actor = Observe(open, command, Coordinator);
        var target = TargetAccess(open, command);
        Neutral(Apply(open, command, actor, At), Decision.Denied);
        foreach (var bad in new[]
        {
            target with { Scope = Scope with { TenantId = Id(20) } },
            target with { Scope = Scope with { CompanyId = Id(20) } },
            target with { Scope = Scope with { CustomerId = Id(20) } },
            target with { Scope = Scope with { CaseId = Id(20) } },
            target with { RequestId = Id(20) }, target with { Action = ActionKind.Close },
            target with { Revision = 0 }, target with { Member = Alternate },
            target with { Member = Assignee with { MembershipId = Id(20) } },
            target with { Active = false }, target with { Eligible = false }
        })
            Neutral(Apply(open, command, actor, At, target: bad), Decision.Denied);
        foreach (var date in new[] { DateOnly.MinValue, DateOnly.MaxValue })
            Neutral(Run(open, command with { Action = new Assign(Assignee, date) }, Coordinator), Decision.Invalid);
        Neutral(Run(open, command with { Action = new Assign(Assignee with { AccountId = Guid.Empty }, Due) },
            Coordinator), Decision.Invalid);
        Neutral(Run(open, command with { Action = new Assign(Assignee with { MembershipId = Guid.Empty }, Due) },
            Coordinator), Decision.Invalid);
    }

    private static void AssignedActionsRequireTheExactCurrentlyAuthorizedMember()
    {
        var assigned = Assigned().State;
        var ack = Acknowledged();
        var work = Working();
        foreach (var item in new (CaseState State, Payload Action)[]
        {
            (assigned, new Acknowledge()), (ack, new Start()),
            (work, new FollowUp(Due.AddDays(1))), (work, new Resolve(ResolutionCode.Addressed))
        })
        {
            var command = Cmd(item.State, item.Action, 110);
            Neutral(Run(item.State, command, Alternate), Decision.Denied);
            Neutral(Run(item.State, command, Assignee with { MembershipId = Id(20) }), Decision.Denied);
            Neutral(Apply(item.State, command, Observe(item.State, command, Assignee) with { Authorized = false }, At),
                Decision.Denied);
        }
        var resolved = Resolved();
        var close = Cmd(resolved, new Close(), 110);
        Neutral(Apply(resolved, close, Observe(resolved, close, Coordinator) with { Authorized = false }, At),
            Decision.Denied);
        Need(Applied(Run(resolved, close, Coordinator)).State.Status == Status.Closed);
    }

    private static void InvalidTransitionEdgesAndNoopFollowUpsDoNotApply()
    {
        var open = Opened();
        var assigned = Assigned().State;
        var ack = Acknowledged();
        var work = Working();
        var resolved = Resolved();
        var closed = Closed();
        Neutral(Run(open, Cmd(open, new Acknowledge(), 110), Assignee), Decision.Denied);
        Neutral(Run(assigned, Cmd(assigned, new Start(), 110), Assignee), Decision.Conflict);
        Neutral(Run(assigned, Cmd(assigned, new Assign(Alternate, Due), 110), Coordinator), Decision.Conflict);
        Neutral(Run(ack, Cmd(ack, new Resolve(ResolutionCode.Addressed), 110), Assignee), Decision.Conflict);
        Neutral(Run(work, Cmd(work, new Close(), 110), Coordinator), Decision.Conflict);
        Neutral(Run(work, Cmd(work, new FollowUp(Due), 110), Assignee), Decision.Conflict);
        Neutral(Run(resolved, Cmd(resolved, new Reopen(ReopenCode.NewInformation), 110), Coordinator), Decision.Conflict);
        Neutral(Run(resolved, Cmd(resolved, new FollowUp(Due.AddDays(1)), 110), Assignee), Decision.Conflict);
        Neutral(Run(closed, Cmd(closed, new Resolve(ResolutionCode.Withdrawn), 110), Assignee), Decision.Conflict);
        Neutral(Run(closed, Cmd(closed, new Close(), 110), Coordinator), Decision.Conflict);
    }

    private static void IrrelevantSourceOrTargetObservationIsRejected()
    {
        var open = Opening();
        var openActor = Observe(null, open, Coordinator);
        var source = SourceAccess(null, open);
        var assigned = Assigned();
        var target = TargetAccess(assigned.State, assigned.Command);
        Neutral(Apply(null, open, openActor, At, source: source, target: target), Decision.Invalid);
        var state = Opened();
        var command = Cmd(state, new Assign(Assignee, Due), 101);
        Neutral(Apply(state, command, Observe(state, command, Coordinator), At, source: source,
            target: TargetAccess(state, command)), Decision.Invalid);
        var ack = Cmd(assigned.State, new Acknowledge(), 102);
        Neutral(Apply(assigned.State, ack, Observe(assigned.State, ack, Assignee), At, source: source),
            Decision.Invalid);
        Neutral(Apply(assigned.State, ack, Observe(assigned.State, ack, Assignee), At, target: target),
            Decision.Invalid);
    }

    private static void ExactOpenReplayRequiresCurrentAuthorityAndReturnsOnlyRepeat()
    {
        var command = Opening();
        var open = Applied(Run(null, command, Coordinator));
        Neutral(Run(open.State, command, Coordinator, open.Receipt, At.AddTicks(1)), Decision.Repeat);
        var fresh = SourceAccess(open.State, command);
        Neutral(Apply(open.State, command, Observe(open.State, command, Coordinator), At,
            source: fresh with { Authorized = false }, previous: open.Receipt), Decision.Denied);
        Neutral(Apply(open.State, command, Observe(null, command, Coordinator), At,
            source: fresh, previous: open.Receipt), Decision.Denied);
    }

    private static void ExactAssignmentAndAcknowledgementReplayAreNeutral()
    {
        var assigned = Assigned();
        Neutral(Run(assigned.State, assigned.Command, Coordinator, assigned.Receipt), Decision.Repeat);
        var ack = Cmd(assigned.State, new Acknowledge(), 102);
        var acknowledged = Applied(Run(assigned.State, ack, Assignee));
        var work = Step(acknowledged.State, new Start(), Assignee, 103);
        Neutral(Run(work, ack, Assignee, acknowledged.Receipt, At.AddTicks(1)), Decision.Repeat);
        Need(assigned.State.Revision == 2 && acknowledged.State.Revision == 3 && work.Revision == 4);
    }

    private static void SameRequestWithDifferentSemanticPayloadConflicts()
    {
        var assigned = Assigned();
        Neutral(Run(assigned.State, assigned.Command with { Action = new Assign(Assignee, Due.AddDays(1)) },
            Coordinator, assigned.Receipt), Decision.Conflict);
        Neutral(Run(assigned.State, assigned.Command with { Action = new Assign(Alternate, Due) },
            Coordinator, assigned.Receipt), Decision.Conflict);
        Neutral(Run(assigned.State, assigned.Command with { ExpectedRevision = 2 },
            Coordinator, assigned.Receipt), Decision.Conflict);
        Neutral(Run(assigned.State, assigned.Command with { Action = new Close() },
            Coordinator, assigned.Receipt), Decision.Conflict);
        var command = Opening();
        var open = Applied(Run(null, command, Coordinator));
        var payload = (Open)command.Action;
        Neutral(Run(open.State, command with { Action = payload with { Category = Category.Other } },
            Coordinator, open.Receipt), Decision.Conflict);
        Neutral(Run(open.State, command with { Action = payload with { Contact = ContactMarker.NotRequested } },
            Coordinator, open.Receipt), Decision.Conflict);
        Neutral(Run(open.State, command with { Action = payload with
            { Source = payload.Source with { ReferenceId = Id(20) } } }, Coordinator, open.Receipt), Decision.Conflict);
        var work = Working();
        var resolve = Cmd(work, new Resolve(ResolutionCode.Addressed), 104);
        var resolved = Applied(Run(work, resolve, Assignee));
        Neutral(Run(resolved.State, resolve with { Action = new Resolve(ResolutionCode.Duplicate) },
            Assignee, resolved.Receipt), Decision.Conflict);
    }

    private static void ForeignOrDifferentActorReceiptIsDeniedWithoutAResult()
    {
        var assigned = Assigned();
        foreach (var key in new[]
        {
            Scope with { TenantId = Id(20) }, Scope with { CompanyId = Id(20) },
            Scope with { CustomerId = Id(20) }, Scope with { CaseId = Id(20) }
        })
        {
            var foreign = assigned.Receipt with { Command = assigned.Command with { Scope = key } };
            Neutral(Run(assigned.State, assigned.Command, Coordinator, foreign), Decision.Denied);
        }
        Neutral(Run(assigned.State, assigned.Command, Coordinator,
            assigned.Receipt with { Command = assigned.Command with { RequestId = Id(20) } }), Decision.Denied);
        Neutral(Run(assigned.State, assigned.Command, Alternate, assigned.Receipt), Decision.Denied);
        Neutral(Run(assigned.State, assigned.Command, Coordinator with { MembershipId = Id(20) },
            assigned.Receipt), Decision.Denied);
    }

    private static void RevokedActorOrTargetCannotUsePriorAssignmentReceipt()
    {
        var assigned = Assigned();
        var actor = Observe(assigned.State, assigned.Command, Coordinator);
        var target = TargetAccess(assigned.State, assigned.Command);
        Neutral(Apply(assigned.State, assigned.Command, actor with { Authorized = false }, At,
            target: target, previous: assigned.Receipt), Decision.Denied);
        Neutral(Apply(assigned.State, assigned.Command, actor with { Active = false }, At,
            target: target, previous: assigned.Receipt), Decision.Denied);
        Neutral(Apply(assigned.State, assigned.Command, actor, At,
            target: target with { Active = false }, previous: assigned.Receipt), Decision.Denied);
        Neutral(Apply(assigned.State, assigned.Command, actor, At,
            target: target with { Eligible = false }, previous: assigned.Receipt), Decision.Denied);
    }

    private static void MissingReceiptOrStaleRevisionDoesNotClaimIdempotence()
    {
        var assigned = Assigned();
        Neutral(Run(assigned.State, assigned.Command, Coordinator), Decision.Conflict);
        var ack = Cmd(assigned.State, new Acknowledge(), 102) with { ExpectedRevision = 1 };
        Neutral(Run(assigned.State, ack, Assignee), Decision.Conflict);
        var open = Applied(Run(null, Opening(), Coordinator));
        Neutral(Run(null, Opening(), Coordinator, open.Receipt), Decision.Invalid);
    }

    private static void AllReceiptsBindImmutableCaseIdentityEvenAfterLaterRevisions()
    {
        var assigned = Assigned();
        var later = Step(assigned.State, new Acknowledge(), Assignee, 102);
        foreach (var current in new[] { assigned.State, later })
        {
            foreach (var changed in new[]
            {
                current with { Source = current.Source with { Kind = SourceKind.ManualInternal } },
                current with { Source = current.Source with { SourceInstanceId = Id(20) } },
                current with { Source = current.Source with { ReferenceId = Id(20) } },
                current with { Category = Category.Other },
                current with { Contact = ContactMarker.NotRequested }
            })
            {
                // All values otherwise match the case and the current observed
                // actor/target. Neither an equal nor divergent replay may probe
                // the receipt of a different immutable origin.
                Neutral(Run(changed, assigned.Command, Coordinator, assigned.Receipt), Decision.Denied);
                Neutral(Run(changed, assigned.Command with { Action = new Assign(Assignee, Due.AddDays(1)) },
                    Coordinator, assigned.Receipt), Decision.Denied);
            }
            Neutral(Run(current, assigned.Command, Coordinator,
                assigned.Receipt with { Identity = null! }), Decision.Denied);
        }
    }

    private static void OldReceiptAfterReopenAndSameMemberReassignmentOnlyRepeats()
    {
        var assigned = Assigned();
        var ack = Cmd(assigned.State, new Acknowledge(), 102);
        var acknowledged = Applied(Run(assigned.State, ack, Assignee));
        var work = Step(acknowledged.State, new Start(), Assignee, 103);
        var resolved = Step(work, new Resolve(ResolutionCode.Addressed), Assignee, 104);
        var closed = Step(resolved, new Close(), Coordinator, 105);
        var reopened = Step(closed, new Reopen(ReopenCode.NewInformation), Coordinator, 106);
        var next = Step(reopened, new Assign(Assignee, Due), Coordinator, 107);
        Need(next.Status == Status.Assigned && next.Assignee == Assignee);
        Neutral(Run(next, ack, Assignee, acknowledged.Receipt), Decision.Repeat);
        Need(next.Status == Status.Assigned && next.Revision == 8);
        var newAcknowledgement = Step(next, new Acknowledge(), Assignee, 108);
        Need(newAcknowledgement.Status == Status.Acknowledged && newAcknowledgement.Revision == 9);
    }

    private static void InconsistentPriorReceiptCannotBeClassifiedAsRepeat()
    {
        var assigned = Assigned();
        foreach (var bad in new[]
        {
            assigned.Receipt with { Revision = 3 },
            assigned.Receipt with { Revision = 1 },
            assigned.Receipt with { Before = Status.Closed },
            assigned.Receipt with { After = Status.InProgress },
            assigned.Receipt with { OccurredAtUtc = DateTime.SpecifyKind(At, DateTimeKind.Unspecified) },
            assigned.Receipt with { OccurredAtUtc = At.AddTicks(1) },
            assigned.Receipt with { Command = assigned.Command with { ExpectedRevision = 0 } },
            assigned.Receipt with { Command = assigned.Command with { Action = new Assign(Alternate, Due) } },
            assigned.Receipt with { Command = assigned.Command with { Action = new Assign(Assignee, Due.AddDays(1)) } }
        })
            Neutral(Run(assigned.State, assigned.Command, Coordinator, bad), Decision.Invalid);
    }

    private static void InvalidCurrentStateShapeCannotBeUsed()
    {
        var assigned = Assigned().State;
        foreach (var invalid in new[]
        {
            assigned with { Status = (Status)0 }, assigned with { Assignee = null },
            assigned with { Assignee = Assignee with { MembershipId = Guid.Empty } },
            assigned with { Due = null }, assigned with { Due = DateOnly.MaxValue },
            assigned with { Resolution = ResolutionCode.Addressed }, assigned with { Revision = 0 },
            assigned with { Source = assigned.Source with { CompanyId = Id(20) } },
            assigned with { Contact = (ContactMarker)0 }, assigned with { ChangedAtUtc = DateTime.MinValue }
        })
            Neutral(Run(invalid, Cmd(invalid, new Acknowledge(), 110) with { ExpectedRevision = 1 }, Assignee),
                Decision.Invalid);
        var open = Opened();
        Neutral(Run(open with { Due = Due }, Cmd(open, new Assign(Assignee, Due), 101), Coordinator),
            Decision.Invalid);
        var resolved = Resolved();
        Neutral(Run(resolved with { Resolution = null }, Cmd(resolved, new Close(), 105), Coordinator),
            Decision.Invalid);
    }

    private static void UtcMonotonicTimeAndRevisionLimitsFailClosed()
    {
        foreach (var bad in new[]
        {
            DateTime.SpecifyKind(At, DateTimeKind.Local),
            DateTime.SpecifyKind(At, DateTimeKind.Unspecified),
            DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc),
            DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc)
        })
            Neutral(Run(null, Opening(), Coordinator, time: bad), Decision.Invalid);
        var open = Opened();
        var assign = Cmd(open, new Assign(Assignee, Due), 101);
        Neutral(Run(open, assign, Coordinator, time: At.AddTicks(-1)), Decision.Invalid);
        var last = open with { Revision = long.MaxValue };
        Neutral(Run(last, Cmd(last, new Assign(Assignee, Due), 101), Coordinator), Decision.Conflict);
        Need(Applied(Run(open, assign, Coordinator, time: At.AddTicks(1))).State.ChangedAtUtc.Ticks == At.Ticks + 1);
    }

    private static void NeutralPayloadCodesAndDatesCannotBeInvented()
    {
        var open = Opening();
        var payload = (Open)open.Action;
        Neutral(Run(null, open with { Action = payload with { Category = (Category)0 } }, Coordinator), Decision.Invalid);
        Neutral(Run(null, open with { Action = payload with { Contact = (ContactMarker)99 } }, Coordinator), Decision.Invalid);
        Neutral(Apply(null, open with { Action = null! }, Observe(null, open, Coordinator), At), Decision.Invalid);
        var work = Working();
        Neutral(Run(work, Cmd(work, new Resolve((ResolutionCode)0), 110), Assignee), Decision.Invalid);
        Neutral(Run(work, Cmd(work, new UnknownAction(), 110), Assignee), Decision.Invalid);
        Neutral(Run(work, Cmd(work, new FollowUp(DateOnly.MinValue), 110), Assignee), Decision.Invalid);
        Neutral(Run(work, Cmd(work, new FollowUp(DateOnly.MaxValue), 110), Assignee), Decision.Invalid);
        var closed = Closed();
        Neutral(Run(closed, Cmd(closed, new Reopen((ReopenCode)99), 110), Coordinator), Decision.Invalid);
    }

    private static void ReopenClearsCurrentAssignmentAndOldAssigneeReplayIsDenied()
    {
        var assigned = Assigned();
        var ack = Cmd(assigned.State, new Acknowledge(), 102);
        var acknowledged = Applied(Run(assigned.State, ack, Assignee));
        var work = Step(acknowledged.State, new Start(), Assignee, 103);
        var resolved = Step(work, new Resolve(ResolutionCode.Addressed), Assignee, 104);
        var closed = Step(resolved, new Close(), Coordinator, 105);
        var reopened = Step(closed, new Reopen(ReopenCode.NewInformation), Coordinator, 106);
        Need(reopened.Assignee is null && reopened.Due is null && reopened.Resolution is null &&
            closed.Assignee == Assignee && closed.Status == Status.Closed);
        Neutral(Run(reopened, ack, Assignee, acknowledged.Receipt), Decision.Denied);
        var next = Step(reopened, new Assign(Alternate, Due), Coordinator, 107);
        Neutral(Run(next, ack, Assignee, acknowledged.Receipt), Decision.Denied);
    }

    private static void SeparateTenantCompanyCustomerAndCaseCannotShareReceipt()
    {
        var first = Applied(Run(null, Opening(), Coordinator));
        foreach (var key in new[]
        {
            Scope with { TenantId = Id(20) }, Scope with { CompanyId = Id(20) },
            Scope with { CustomerId = Id(20) }, Scope with { CaseId = Id(20) }
        })
        {
            var other = Applied(Run(null, Opening(key), Coordinator));
            Need(other.State.Scope == key && other.State != first.State);
            Neutral(Run(other.State, Opening(key), Coordinator, first.Receipt), Decision.Denied);
            Neutral(Run(first.State, Opening(key), Coordinator), Decision.Denied);
        }
    }

    private static void MinimalStateAndReceiptDiagnosticsAreRedacted()
    {
        var command = Opening();
        var first = Applied(Run(null, command, Coordinator));
        Need(first.State.ToString() == nameof(CaseState) && first.Receipt.ToString() == nameof(Receipt) && first.Receipt.Identity.ToString() == nameof(CaseIdentity) &&
            first.State.Scope.ToString() == nameof(CaseKey) && first.State.Source.ToString() == nameof(SourceRef) &&
            Coordinator.ToString() == nameof(MemberRef) && command.ToString() == nameof(Command) &&
            command.Action.ToString() == nameof(Open) &&
            Observe(null, command, Coordinator).ToString() == nameof(ActorObservation) &&
            SourceAccess(null, command).ToString() == nameof(SourceObservation));
        foreach (Payload action in new Payload[]
        {
            new Assign(Assignee, Due), new Acknowledge(), new Start(), new FollowUp(Due),
            new Resolve(ResolutionCode.Withdrawn), new Close(), new Reopen(ReopenCode.NewInformation)
        })
            Need(action.ToString() == action.GetType().Name);
        var outcome = Run(null, command, Coordinator);
        Need(outcome.ToString() == nameof(Outcome));
        Need(typeof(CaseState).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).SequenceEqual(
            new[] { "Assignee", "Category", "ChangedAtUtc", "Contact", "Due", "Resolution", "Revision",
                "Scope", "Source", "Status" }));
        Need(typeof(Receipt).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).SequenceEqual(
            new[] { "Actor", "After", "Before", "Command", "Identity", "OccurredAtUtc", "Revision" }));
    }

    private static (CoordinatorAccess Access, AssigneeEligibility Eligibility) ReadFor(CaseState state)
    {
        var identity = new CaseIdentity(state.Scope, state.Source, state.Category, state.Contact);
        return (new(identity, state.Revision, Id(200), Coordinator, true, true),
            new(identity, state.Revision, Id(200), Assignee, Eligibility.Ineligible));
    }

    private static void WithdrawalFlagsTheSameUnresolvedCaseWithoutATransition()
    {
        var assigned = Assigned();
        var ack = Step(assigned.State, new Acknowledge(), Assignee, 102);
        var start = Cmd(ack, new Start(), 103);
        var (work, receipt) = Applied(Run(ack, start, Assignee));
        var (access, eligibility) = ReadFor(work);
        var original = work with { };
        Need(FindHandoff(work, Coordinator, Id(199), access with { ReadId = Id(199) },
            eligibility with { ReadId = Id(199), Current = Eligibility.Eligible }) is null);
        var flag = FindHandoff(work, Coordinator, Id(200), access, eligibility);
        Need(flag == new HandoffNeeded(Scope.CaseId, 4, Due) &&
            FindHandoff(work, Coordinator, Id(200), access, eligibility) == flag);
        Need(work == original && work.Status == Status.InProgress && work.Assignee == Assignee &&
            work.Resolution is null && work.Due == Due && work.ChangedAtUtc == At &&
            receipt.Identity == assigned.Receipt.Identity && receipt.Command == start &&
            receipt.Revision == work.Revision && assigned.Receipt.Command.Action == new Assign(Assignee, Due));
        var resolve = Cmd(work, new Resolve(ResolutionCode.Addressed), 104);
        Neutral(Apply(work, resolve, Observe(work, resolve, Assignee) with { Authorized = false }, At), Decision.Denied);
        Neutral(Run(work, Cmd(work, new Assign(Alternate, Due), 105), Coordinator), Decision.Conflict);
        Need(flag!.ToString() == nameof(HandoffNeeded) && access.ToString() == nameof(CoordinatorAccess) &&
            eligibility.ToString() == nameof(AssigneeEligibility));
    }

    private static void OnlyIndependentExactCurrentObservationsCanRevealAHandoff()
    {
        var state = Working();
        var (access, eligibility) = ReadFor(state);
        void Hidden(CoordinatorAccess? a, AssigneeEligibility? e) =>
            Need(FindHandoff(state, Coordinator, Id(200), a, e) is null);
        Hidden(null, eligibility);
        Hidden(access, null);
        Hidden(access with { Active = false }, eligibility);
        Hidden(access with { Authorized = false }, eligibility);
        Hidden(access with { Coordinator = Alternate }, eligibility);
        Hidden(access with { Revision = 3 }, eligibility);
        Hidden(access, eligibility with { Revision = 3 });
        Hidden(access with { ReadId = Id(201) }, eligibility);
        Hidden(access, eligibility with { ReadId = Id(201) });
        Hidden(access, eligibility with { Member = Assignee with { MembershipId = Id(201) } });
        Hidden(access, eligibility with { Member = Assignee with { AccountId = Id(201) } });
        foreach (var value in new[] { Eligibility.Unknown, Eligibility.Eligible, (Eligibility)99 })
            Hidden(access, eligibility with { Current = value });
        foreach (var viewer in new[] { Assignee, Alternate, Assignee with { MembershipId = Id(201) } })
            Need(FindHandoff(state, viewer, Id(200), access, eligibility) is null);
        Need(FindHandoff(state, Assignee, Id(200), access with { Coordinator = Assignee }, eligibility) is null);
        Need(FindHandoff(state, Coordinator, Guid.Empty, access with { ReadId = Guid.Empty },
            eligibility with { ReadId = Guid.Empty }) is null);
        var identity = access.Identity;
        foreach (var foreign in new[]
        {
            identity with { Scope = Scope with { TenantId = Id(210) } },
            identity with { Scope = Scope with { CompanyId = Id(210) } },
            identity with { Scope = Scope with { CustomerId = Id(210) } },
            identity with { Scope = Scope with { CaseId = Id(210) } },
            identity with { Source = state.Source with { SourceInstanceId = Id(210) } },
            identity with { Source = state.Source with { ReferenceId = Id(210) } },
            identity with { Category = Category.Other }, identity with { Contact = ContactMarker.Unknown }
        })
        {
            Hidden(access with { Identity = foreign }, eligibility);
            Hidden(access, eligibility with { Identity = foreign });
            Hidden(access with { Identity = foreign }, eligibility with { Identity = foreign });
        }
    }

    private static void HandoffUsesOnlyOutstandingWorkAndItsRecordedDueDate()
    {
        foreach (var state in new[] { Assigned().State, Acknowledged(), Working(),
            Step(Working(), new FollowUp(Due.AddDays(2)), Assignee, 104) })
        {
            var (access, eligibility) = ReadFor(state);
            Need(FindHandoff(state, Coordinator, Id(200), access, eligibility) ==
                new HandoffNeeded(Scope.CaseId, state.Revision, state.Due!.Value));
        }
        foreach (var state in new[] { Opened(), Resolved(), Closed(), Working() with { Due = null },
            Working() with { Assignee = null }, Working() with { Resolution = ResolutionCode.Withdrawn } })
        {
            var (access, eligibility) = ReadFor(state);
            Need(FindHandoff(state, Coordinator, Id(200), access, eligibility) is null);
        }
    }

    public static int Main()
    {
        (string Name, Action Run)[] cases =
        [
            (nameof(FullLifecyclePreservesNeutralMarkerAndPriorHistory), FullLifecyclePreservesNeutralMarkerAndPriorHistory),
            (nameof(ScopeAndSourceBindingMustBeCompleteAndExact), ScopeAndSourceBindingMustBeCompleteAndExact),
            (nameof(OpeningNeedsExactCurrentAuthorizedSourceObservation), OpeningNeedsExactCurrentAuthorizedSourceObservation),
            (nameof(ActorObservationBindsCurrentScopeRequestActionAndRevision), ActorObservationBindsCurrentScopeRequestActionAndRevision),
            (nameof(AssignmentNeedsExactEligibleTargetAndBoundedDueDate), AssignmentNeedsExactEligibleTargetAndBoundedDueDate),
            (nameof(AssignedActionsRequireTheExactCurrentlyAuthorizedMember), AssignedActionsRequireTheExactCurrentlyAuthorizedMember),
            (nameof(InvalidTransitionEdgesAndNoopFollowUpsDoNotApply), InvalidTransitionEdgesAndNoopFollowUpsDoNotApply),
            (nameof(IrrelevantSourceOrTargetObservationIsRejected), IrrelevantSourceOrTargetObservationIsRejected),
            (nameof(ExactOpenReplayRequiresCurrentAuthorityAndReturnsOnlyRepeat), ExactOpenReplayRequiresCurrentAuthorityAndReturnsOnlyRepeat),
            (nameof(ExactAssignmentAndAcknowledgementReplayAreNeutral), ExactAssignmentAndAcknowledgementReplayAreNeutral),
            (nameof(SameRequestWithDifferentSemanticPayloadConflicts), SameRequestWithDifferentSemanticPayloadConflicts),
            (nameof(ForeignOrDifferentActorReceiptIsDeniedWithoutAResult), ForeignOrDifferentActorReceiptIsDeniedWithoutAResult),
            (nameof(RevokedActorOrTargetCannotUsePriorAssignmentReceipt), RevokedActorOrTargetCannotUsePriorAssignmentReceipt),
            (nameof(MissingReceiptOrStaleRevisionDoesNotClaimIdempotence), MissingReceiptOrStaleRevisionDoesNotClaimIdempotence),
            (nameof(AllReceiptsBindImmutableCaseIdentityEvenAfterLaterRevisions), AllReceiptsBindImmutableCaseIdentityEvenAfterLaterRevisions),
            (nameof(OldReceiptAfterReopenAndSameMemberReassignmentOnlyRepeats), OldReceiptAfterReopenAndSameMemberReassignmentOnlyRepeats),
            (nameof(InconsistentPriorReceiptCannotBeClassifiedAsRepeat), InconsistentPriorReceiptCannotBeClassifiedAsRepeat),
            (nameof(InvalidCurrentStateShapeCannotBeUsed), InvalidCurrentStateShapeCannotBeUsed),
            (nameof(UtcMonotonicTimeAndRevisionLimitsFailClosed), UtcMonotonicTimeAndRevisionLimitsFailClosed),
            (nameof(NeutralPayloadCodesAndDatesCannotBeInvented), NeutralPayloadCodesAndDatesCannotBeInvented),
            (nameof(ReopenClearsCurrentAssignmentAndOldAssigneeReplayIsDenied), ReopenClearsCurrentAssignmentAndOldAssigneeReplayIsDenied),
            (nameof(SeparateTenantCompanyCustomerAndCaseCannotShareReceipt), SeparateTenantCompanyCustomerAndCaseCannotShareReceipt),
            (nameof(MinimalStateAndReceiptDiagnosticsAreRedacted), MinimalStateAndReceiptDiagnosticsAreRedacted),
            (nameof(WithdrawalFlagsTheSameUnresolvedCaseWithoutATransition), WithdrawalFlagsTheSameUnresolvedCaseWithoutATransition),
            (nameof(OnlyIndependentExactCurrentObservationsCanRevealAHandoff), OnlyIndependentExactCurrentObservationsCanRevealAHandoff),
            (nameof(HandoffUsesOnlyOutstandingWorkAndItsRecordedDueDate), HandoffUsesOnlyOutstandingWorkAndItsRecordedDueDate)
        ];
        var failed = 0;
        foreach (var test in cases)
        {
            try
            {
                test.Run();
                Console.WriteLine("PASS " + test.Name);
            }
            catch
            {
                failed++;
                Console.WriteLine("FAIL " + test.Name);
            }
        }
        Console.WriteLine($"Results: {cases.Length - failed}/{cases.Length} passed");
        return failed == 0 ? 0 : 1;
    }
}
