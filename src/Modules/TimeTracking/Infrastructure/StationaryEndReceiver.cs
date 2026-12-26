using CraftOS.Context;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

// Trusted result for ONE online end. Only the verifier resolves the case,
// workplace and card assignment. Neither an HTTP model nor a general session.
internal sealed record StationaryEndProof(Guid ChallengeId, Guid TerminalSessionId, Guid EventId, Guid CaseId,
    StampWorkplace Workplace, Guid UserId, Guid MembershipId, Guid TerminalId, long TerminalRevision,
    Guid CardAssignmentId, long CardRevision)
{
    public override string ToString() => nameof(StationaryEndProof);

    internal void Check(StampWorkplace workplace, ModuleActor actor, Guid eventId, StationaryEndAttempt attempt)
    {
        if (ChallengeId == Guid.Empty || ChallengeId != attempt.ChallengeId ||
            TerminalSessionId == Guid.Empty || CaseId == Guid.Empty ||
            EventId == Guid.Empty || EventId != eventId || Workplace != workplace ||
            Workplace.Person.TenantId != actor.TenantId || UserId == Guid.Empty || UserId != actor.UserId ||
            MembershipId == Guid.Empty || MembershipId != actor.MembershipId ||
            TerminalId == Guid.Empty || TerminalRevision <= 0 ||
            CardAssignmentId == Guid.Empty || CardRevision <= 0)
            throw Forbidden();
    }
}

// Server-side reference only. Possession of this value is not authentication.
internal readonly record struct StationaryEndAttempt(Guid ChallengeId)
{
    public override string ToString() => nameof(StationaryEndAttempt);
}

// The trusted, purpose-bound verifier is chosen at composition. Verify must atomically
// consume a fresh challenge and independently validate both terminal and card.
// Recheck must re-read the SAME verification and current authorization, keeping
// the registrations stable through commit. Any uncertainty denies the tap.
// No implementation or credential provisioning is registered in the host.
internal interface IStationaryEndVerifier
{
    Task<StationaryEndProof?> Verify(StationaryEndAttempt attempt, CancellationToken ct);
    Task<StationaryEndProof?> Recheck(StationaryEndAttempt attempt, CancellationToken ct);
}

internal sealed record StationaryEndReceipt(Guid EventId, DateTimeOffset At, bool Created);

// This port cannot start a shift, claim completeness, reconcile or withdraw.
// The existing authenticated personal scope is an independent prerequisite.
// A terminal proof never establishes or impersonates that personal scope.
internal interface IStationaryEndReceiver
{
    Task<StationaryEndReceipt> Receive(Guid tenant, Guid company, Guid eventId,
        StationaryEndAttempt attempt, CancellationToken ct);
}

internal sealed partial class PendingStampJournal
{
    internal IStationaryEndReceiver StationaryEnds(IStationaryEndVerifier verifier, TimeProvider? clock = null) =>
        new Receiver(this, verifier ?? throw new ArgumentNullException(nameof(verifier)), clock ?? TimeProvider.System);

    // Keep the journal and the authority private to the receiving side.
    private sealed class Receiver(PendingStampJournal journal, IStationaryEndVerifier verifier,
        TimeProvider clock) : IStationaryEndReceiver
    {
        public Task<StationaryEndReceipt> Receive(Guid tenant, Guid company, Guid eventId,
            StationaryEndAttempt attempt, CancellationToken ct) =>
            journal.ReceiveEnd(tenant, company, eventId, attempt, verifier, clock, ct);
    }

    private Task<StationaryEndReceipt> ReceiveEnd(Guid tenant, Guid company, Guid eventId,
        StationaryEndAttempt attempt, IStationaryEndVerifier verifier, TimeProvider clock, CancellationToken ct) =>
        Within(tenant, company, async (workplace, actor) =>
        {
            if (eventId == Guid.Empty) throw Invalid();
            if (attempt.ChallengeId == Guid.Empty) throw Forbidden();
            var proof = await verifier.Verify(attempt, ct) ?? throw Forbidden();
            proof.Check(workplace, actor, eventId, attempt);

            async Task<StampAdmissionProof> Registration()
            {
                var current = await authority.StationaryRegistration(proof, ct);
                if (current is null || current.Connection is null || current.SourceRevision != proof.TerminalRevision ||
                    current.CardAssignmentId != proof.CardAssignmentId || current.CardRevision != proof.CardRevision ||
                    !current.Connection.AllowsStationaryEnd(workplace.Person, proof.TerminalId, proof.CardAssignmentId))
                    throw Forbidden();
                return current;
            }

            // A revoked registration must not reveal whether an event is known.
            var registration = await Registration();
            // Scope, lookup, clock, journal write and revalidation all run
            // under the same existing personnel and exclusive person locks.
            var state = await LoadCase(workplace, actor, proof.CaseId, ct);
            var prior = state.Events.SingleOrDefault(row => row.Id == eventId);
            DateTimeOffset at;
            if (prior is not null)
            {
                if (prior.Channel != (int)StampChannel.StationaryNfc || prior.Action != (int)StampAction.End ||
                    prior.Source != proof.TerminalId || prior.SourceRevision != proof.TerminalRevision ||
                    prior.Card != proof.CardAssignmentId || prior.CardRevision != proof.CardRevision)
                    throw Conflict();
                at = prior.Event.At;
            }
            else
            {
                if (state.Events.Any(row => row.Action == (int)StampAction.End ||
                        row.Channel != (int)StampChannel.Mobile) ||
                    await Resolved(workplace, proof.CaseId, ct) is not null ||
                    await AmbiguousEnd(workplace.Person, proof.CaseId, eventId, ct))
                    throw Conflict();

                at = clock.GetUtcNow();
                if (at.Offset != TimeSpan.Zero || at.UtcTicks <= 0 || at.UtcTicks >= DateTimeOffset.MaxValue.UtcTicks ||
                    state.Events.Length != 0 && at.UtcTicks <= state.Events[^1].Ticks)
                    throw Conflict();
            }

            var stamp = new StampEvent(eventId, StampAction.End, at, StampChannel.StationaryNfc, proof.TerminalId);
            var created = await AdmitLocked(workplace, actor, proof.CaseId, stamp, registration, ct, state);
            if (await verifier.Recheck(attempt, ct) != proof) throw Forbidden();
            await Registration();
            return new StationaryEndReceipt(eventId, at, created);
        }, ct);

    // The station cannot choose between pending shifts or reuse a person's
    // event ID in another case. Never return another branch's identifiers.
    private Task<bool> AmbiguousEnd(StampScope person, Guid caseId, Guid eventId, CancellationToken ct) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM time_tracking.stamp_event e
                WHERE e.tenant_id={person.TenantId} AND e.company_id={person.CompanyId}
                    AND e.employee_id={person.EmployeeId} AND e.id={eventId}
            ) OR EXISTS (
                SELECT 1 FROM time_tracking.stamp_case c
                WHERE c.tenant_id={person.TenantId} AND c.company_id={person.CompanyId}
                    AND c.employee_id={person.EmployeeId} AND c.id<>{caseId}
                    AND NOT EXISTS (SELECT 1 FROM time_tracking.stamp_resolution r
                        WHERE r.tenant_id=c.tenant_id AND r.company_id=c.company_id
                            AND r.employee_id=c.employee_id AND r.case_id=c.id)
            ) AS "Value"
            """).SingleAsync(ct);
}
