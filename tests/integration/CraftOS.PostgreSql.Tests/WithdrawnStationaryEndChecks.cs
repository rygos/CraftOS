using CraftOS.Context;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static partial class PendingStampChecks
{
    // An admission receipt acknowledges the original event only. It cannot
    // undo a withdrawal or assert that the event paid or closed a shift.
    private static async Task VerifyWithdrawnEnd(PendingStampJournal journal, PendingStampJournal competing,
        SimulatedStampReader reader, Authority registry, EndClock clock, StationaryEndReceipt admitted,
        CancellationToken ct)
    {
        var proof = reader.Current;
        var scope = proof.Workplace.Person;
        var tenant = scope.TenantId;
        var company = scope.CompanyId;
        var request = Guid.NewGuid();
        Task<StampJournalReceipt> Withdraw() => journal.Withdraw(tenant, company, proof.CaseId, request, ct);
        var removed = await Withdraw();
        Assert.Null(removed.ShiftId);
        var reads = clock.Reads;
        var expected = admitted with { Created = false };

        Task<StationaryEndReceipt> Receive(PendingStampJournal connection, StationaryEndAttempt attempt) =>
            connection.StationaryEnds(reader, clock).Receive(tenant, company, reader.Current.EventId, attempt, ct);

        // Two independent PostgreSQL connections present the same attempt.
        // Exactly one can consume it, even on the historical receipt path.
        var once = reader.Tap();
        async Task<StationaryEndReceipt?> Replay(PendingStampJournal connection)
        {
            try { return await Receive(connection, once); }
            catch (ModuleException error) when (error.Failure == Failure.Forbidden) { return null; }
        }
        var replies = await Task.WhenAll(Replay(journal), Replay(competing));
        Assert.Equal(expected, Assert.Single(replies, result => result is not null));
        Assert.Single(replies, result => result is null);
        await Refused(Failure.Forbidden, () => Receive(journal, once));

        reader.CardStopped = true;
        await Refused(Failure.Forbidden, () => Receive(journal, reader.Tap()));
        reader.CardStopped = false;
        registry.Revoked = true;
        await Refused(Failure.Forbidden, () => Receive(journal, reader.Tap()));
        registry.Revoked = false;

        // The new registration is valid, but cannot inherit the original receipt.
        registry.CardRevision++;
        reader.Current = proof with { CardRevision = registry.CardRevision };
        await Refused(Failure.Conflict, () => Receive(journal, reader.Tap()));
        registry.CardRevision = proof.CardRevision;
        registry.SourceRevision++;
        reader.Current = proof with { TerminalRevision = registry.SourceRevision };
        await Refused(Failure.Conflict, () => Receive(journal, reader.Tap()));
        registry.SourceRevision = proof.TerminalRevision;
        reader.Current = proof with { CaseId = Guid.Empty };
        await Refused(Failure.Forbidden, () => Receive(journal, reader.Tap()));
        reader.Current = proof with { CaseId = Guid.NewGuid() };
        await Refused(Failure.Conflict, () => Receive(journal, reader.Tap()));
        reader.Current = proof with { EventId = Guid.NewGuid() };
        await Refused(Failure.Conflict, () => Receive(journal, reader.Tap()));
        reader.Current = proof;
        Assert.Equal(expected, await Receive(competing, reader.Tap()));
        Assert.Equal(reads, clock.Reads);

        var late = registry.At(StampAction.Start, admitted.At.AddHours(-1));
        await Refused(Failure.Conflict, () => journal.Admit(tenant, company, proof.CaseId, late, ct));
        await Refused(Failure.Conflict, () => journal.Reconcile(tenant, company, proof.CaseId, Guid.NewGuid(), ct));
        Assert.Equal(removed, await Withdraw());
    }
}
