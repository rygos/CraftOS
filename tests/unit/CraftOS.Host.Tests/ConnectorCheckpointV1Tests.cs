using System.Collections.Immutable;
using CraftOS.Integrations;
using Xunit;
using static CraftOS.Integrations.ConnectorCheckpointV1;

namespace CraftOS.Host.Tests;

public sealed class ConnectorCheckpointV1Tests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly Scope Source = new(Id(1), Id(2), Id(3), Id(4), 1);
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 0, 0, 0, TimeSpan.Zero);

    private static Observation At(int seconds = 0, Scope? scope = null, Permit permit = Permit.Allowed,
        bool online = true) => new(scope ?? Source, permit, online, Now.AddSeconds(seconds), Now.AddDays(1));

    private static Progress Fresh(Scope? scope = null) =>
        Assert.IsType<Progress>(Progress.Create(scope ?? Source, At(scope: scope)));

    private static Batch Make(int id = 100, int count = 2, Checkpoint? previous = null, Scope? scope = null)
    {
        var owner = scope ?? Source;
        var point = previous ?? new Checkpoint(0, null);
        return new(Contract, owner, Id(id), point, point.Position + count,
            [.. Enumerable.Range(1, count).Select(i => (Item?)new Item(owner, point.Position + i,
                Id(1000 + i), new string('a', 64)))]);
    }

    private static Progress Applied(Result result, Disposition expected)
    {
        Assert.Equal(expected, result.Disposition);
        return Assert.IsType<Progress>(result.Next);
    }

    private static void Neutral(Result result, Disposition expected)
    {
        Assert.Equal(expected, result.Disposition);
        Assert.Null(result.Next);
    }

    private static Progress Begun(Batch batch, Progress? progress = null, int seconds = 0) =>
        Applied((progress ?? Fresh(batch.Scope)).Begin(batch, At(seconds, batch.Scope)), Disposition.Begun);

    private static Progress Started(Batch batch, Progress? progress = null, int id = 200, int seconds = 1) =>
        Applied((progress ?? Begun(batch)).Start(Id(id), At(seconds, batch.Scope)), Disposition.AttemptStarted);

    private static Receipt Ack(Batch batch, int attempt = 1, int attemptId = 200, int issued = 1,
        int receiptId = 300, int recorded = 2, ReceiptKind kind = ReceiptKind.WholeBatchAccepted) =>
        new(batch, new(Id(attemptId), attempt, Now.AddSeconds(issued)), Id(receiptId),
            kind, kind == ReceiptKind.WholeBatchAccepted ? batch.Items.Length : 0, Now.AddSeconds(recorded));

    [Fact]
    public void WholeAcceptedBatchAdvancesOnceAndAllowsOnlyExactSuccessor()
    {
        var batch = Make();
        var initial = Fresh();
        var ready = Begun(batch, initial);
        var running = Started(batch, ready);
        var receipt = Ack(batch);
        var next = Applied(running.Acknowledge(receipt, At(2)), Disposition.Accepted);
        Assert.Equal(new Checkpoint(0, null), initial.Checkpoint);
        Assert.Equal(new Checkpoint(0, null), ready.Checkpoint);
        Assert.Equal(new Checkpoint(0, null), running.Checkpoint);
        Assert.Equal(new Checkpoint(2, batch.Id), next.Checkpoint);
        Assert.Equal(Stage.Idle, next.Stage);
        Assert.Equal(0, next.AttemptCount);
        Neutral(next.Acknowledge(receipt, At(3)), Disposition.Repeat);
        Neutral(next.Begin(batch, At(3)), Disposition.Repeat);
        Neutral(next.Begin(Make(101), At(3)), Disposition.Conflict);
        var successor = Make(101, previous: next.Checkpoint);
        var active = Started(successor, Begun(successor, next, 3), 201, 4);
        var completed = Applied(active.Acknowledge(Ack(successor, attemptId: 201, issued: 4, receiptId: 301, recorded: 5),
            At(5)), Disposition.Accepted);
        Assert.Equal(new Checkpoint(4, successor.Id), completed.Checkpoint);
        Assert.Equal(new Checkpoint(2, batch.Id), next.Checkpoint);
        Neutral(completed.Acknowledge(receipt, At(6)), Disposition.Denied);
    }

    [Fact]
    public void StructuralBatchRepeatDoesNotUseImmutableArrayReferenceEquality()
    {
        var batch = Make();
        var independentlyConstructed = Make();
        Assert.True(batch.Same(independentlyConstructed));
        var ready = Begun(batch);
        Neutral(ready.Begin(independentlyConstructed, At()), Disposition.Repeat);
        var changed = batch with { Items = batch.Items.SetItem(1, batch.Items[1]! with { Fingerprint = new string('b', 64) }) };
        Neutral(ready.Begin(changed, At()), Disposition.Conflict);
        Neutral(ready.Begin(Make(101), At()), Disposition.Blocked);
        var active = Started(batch, ready);
        var receipt = Ack(independentlyConstructed);
        var next = Applied(active.Acknowledge(receipt, At(2)), Disposition.Accepted);
        Neutral(next.Acknowledge(Ack(batch), At(3)), Disposition.Repeat);
        Neutral(next.Begin(changed, At(3)), Disposition.Conflict);
    }

    [Fact]
    public void RegistrationScopeAndEveryCurrentScopeFieldAreExact()
    {
        foreach (var other in ForeignScopes())
        {
            Assert.Null(Progress.Create(Source, At(scope: other)));
            var first = Fresh();
            Neutral(first.Begin(Make(scope: other), At()), Disposition.Denied);
            Neutral(first.Begin(Make(), At(scope: other)), Disposition.Denied);
            var active = Started(Make());
            Neutral(active.Start(Id(201), At(2, other)), Disposition.Denied);
            Neutral(active.Acknowledge(Ack(Make()), At(2, other)), Disposition.Denied);
            Neutral(active.Acknowledge(Ack(Make(scope: other)), At(2)), Disposition.Denied);
        }
        foreach (var invalid in new[] { Source with { TenantId = Guid.Empty }, Source with { CompanyId = Guid.Empty },
            Source with { SourceId = Guid.Empty }, Source with { ConnectorInstanceId = Guid.Empty }, Source with { Generation = 0 } })
            Assert.Null(Progress.Create(invalid, At(scope: invalid)));
    }

    private static Scope[] ForeignScopes() =>
        [Source with { TenantId = Id(9) }, Source with { CompanyId = Id(9) }, Source with { SourceId = Id(9) },
         Source with { ConnectorInstanceId = Id(9) }, Source with { Generation = 2 }];

    [Fact]
    public void CurrentObservationMustBeValidBeforeAnyRepeatOrReceiptDisclosure()
    {
        var batch = Make();
        var active = Started(batch);
        var receipt = Ack(batch);
        var completed = Applied(active.Acknowledge(receipt, At(2)), Disposition.Accepted);
        Observation[] invalid =
        [
            At(3, permit: Permit.Revoked), At(3, permit: Permit.Unknown), At(3) with { Permit = (Permit)99 },
            At(3) with { ExpiresUtc = Now.AddSeconds(3) }, At(3) with { ExpiresUtc = Now },
            At(3) with { NowUtc = Now.AddSeconds(3).ToOffset(TimeSpan.FromHours(1)) },
            At(3) with { ExpiresUtc = Now.AddDays(1).ToOffset(TimeSpan.FromHours(1)) },
            At(1), At(3) with { Scope = null }, At(3, Source with { Generation = 2 })
        ];
        foreach (var observation in invalid)
        {
            Neutral(completed.Begin(batch, observation), Disposition.Denied);
            Neutral(completed.Acknowledge(receipt, observation), Disposition.Denied);
        }
        Neutral(completed.Acknowledge(receipt, null), Disposition.Denied);
        Neutral(active.Acknowledge(receipt, At(2, permit: Permit.Revoked)), Disposition.Denied);
        Assert.Null(Progress.Create(Source, At(online: false)));
        Assert.Null(Progress.Create(Source, At(permit: Permit.Revoked)));
        Assert.Null(Progress.Create(Source, null));
    }

    [Fact]
    public void BatchWholeValidationRejectsLateInvalidRowAndMixedScope()
    {
        var batch = Make(count: MaximumItems);
        var valid = Begun(batch);
        Assert.Equal(Stage.Ready, valid.Stage);
        var original = batch.Items[^1]!;
        foreach (var row in new Item?[] { null, original with { LocalId = Guid.Empty },
            original with { LocalId = batch.Items[0]!.LocalId }, original with { Position = original.Position - 1 },
            original with { Fingerprint = null }, original with { Fingerprint = new string('A', 64) },
            original with { Fingerprint = new string('a', 63) }, original with { Fingerprint = new string('a', 65) },
            original with { Fingerprint = new string('g', 64) } })
            Neutral(Fresh().Begin(batch with { Items = batch.Items.SetItem(batch.Items.Length - 1, row) }, At()),
                Disposition.Denied);
        foreach (var scope in ForeignScopes())
            Neutral(Fresh().Begin(batch with { Items = batch.Items.SetItem(batch.Items.Length - 1, original with { Scope = scope }) },
                At()), Disposition.Denied);
        Assert.Equal(new Checkpoint(0, null), valid.Checkpoint);
    }

    [Fact]
    public void InvalidVersionBoundsAndCursorOverflowNeverBegin()
    {
        var batch = Make();
        Batch[] invalid = [batch with { Version = "craftos.connector-checkpoint/2" }, batch with { Version = null },
            batch with { Id = Guid.Empty }, batch with { Previous = null },
            batch with { Previous = new(-1, null) }, batch with { Previous = new(0, Id(7)) },
            batch with { Previous = new(1, null) }, batch with { Previous = new(1, Guid.Empty) },
            batch with { Previous = new(1, batch.Id) }, batch with { Items = default },
            Make(count: 0), Make(count: MaximumItems + 1), batch with { EndPosition = 3 },
            batch with { Previous = new(long.MaxValue, Id(5)), EndPosition = long.MinValue }];
        foreach (var item in invalid) Neutral(Fresh().Begin(item, At()), Disposition.Denied);
        Neutral(Fresh().Begin(null, At()), Disposition.Denied);
        var theoreticalLast = Make(count: 1, previous: new(long.MaxValue - 1, Id(5)));
        Neutral(Fresh().Begin(theoreticalLast, At()), Disposition.Conflict);
    }

    [Fact]
    public void ReceiptBindsEveryBatchFieldAndCurrentAttemptBeforeLookup()
    {
        var batch = Make();
        var active = Started(batch);
        var receipt = Ack(batch);
        var alternate = Make(101);
        var changed = batch with { Items = batch.Items.SetItem(0, batch.Items[0]! with { Fingerprint = new string('b', 64) }) };
        var changedPrevious = Make(previous: new Checkpoint(10, Id(90)));
        foreach (var foreign in new[] { alternate, changed, changedPrevious, Make(count: 1) })
        {
            var supplied = receipt with { Batch = foreign, AcceptedCount = foreign.Items.Length };
            Neutral(active.Acknowledge(supplied, At(2)), Disposition.Denied);
        }
        foreach (var attempt in new[] { receipt.Attempt! with { Id = Id(999) },
            receipt.Attempt! with { Number = 2 }, receipt.Attempt! with { IssuedUtc = Now } })
            Neutral(active.Acknowledge(receipt with { Attempt = attempt }, At(2)), Disposition.Denied);
        var completed = Applied(active.Acknowledge(receipt, At(2)), Disposition.Accepted);
        Neutral(completed.Acknowledge(receipt with { Batch = changed }, At(3)), Disposition.Denied);
        Neutral(completed.Acknowledge(receipt with { Id = Id(999) }, At(3)), Disposition.Conflict);
        Neutral(completed.Acknowledge(receipt with { RecordedUtc = Now.AddSeconds(3) }, At(3)), Disposition.Conflict);
    }

    [Fact]
    public void ForeignReceiptWithSameIdsCannotReplayAcrossEachScopeDimension()
    {
        var receipt = Ack(Make());
        foreach (var scope in ForeignScopes())
        {
            var own = Make(scope: scope);
            var active = Started(own);
            Neutral(active.Acknowledge(receipt, At(2, scope)), Disposition.Denied);
            var completed = Applied(active.Acknowledge(Ack(own), At(2, scope)), Disposition.Accepted);
            Neutral(completed.Acknowledge(receipt, At(3, scope)), Disposition.Denied);
            Assert.Equal(new Checkpoint(2, own.Id), completed.Checkpoint);
        }
    }

    [Fact]
    public void PartialOrMalformedAcknowledgementCannotAdvance()
    {
        var batch = Make();
        var active = Started(batch);
        var receipt = Ack(batch);
        foreach (var invalid in new[] { receipt with { AcceptedCount = 1 }, receipt with { AcceptedCount = 3 },
            receipt with { Kind = (ReceiptKind)99 }, receipt with { Id = Guid.Empty }, receipt with { Batch = null },
            receipt with { Attempt = null }, receipt with { Attempt = receipt.Attempt! with { Number = 0 } },
            receipt with { Attempt = receipt.Attempt! with { Id = Guid.Empty } },
            receipt with { Kind = ReceiptKind.DefinitelyNotAccepted },
            receipt with { RecordedUtc = Now }, receipt with { RecordedUtc = Now.AddSeconds(3) },
            receipt with { RecordedUtc = Now.AddSeconds(2).ToOffset(TimeSpan.FromHours(1)) } })
            Neutral(active.Acknowledge(invalid, At(2)), Disposition.Denied);
        Neutral(active.Acknowledge(null, At(2)), Disposition.Denied);
        Assert.Equal(Stage.InFlight, active.Stage);
        Assert.Equal(new Checkpoint(0, null), active.Checkpoint);
    }

    [Fact]
    public void OfflineIsNeutralAndDoesNotAdvanceOrConsumeAnAttempt()
    {
        var batch = Make();
        var initial = Fresh();
        Neutral(initial.Begin(batch, At(online: false)), Disposition.Offline);
        var ready = Begun(batch);
        Neutral(ready.Start(Id(200), At(1, online: false)), Disposition.Offline);
        Assert.Equal(0, ready.AttemptCount);
        var active = Started(batch, ready);
        Neutral(active.Acknowledge(Ack(batch), At(2, online: false)), Disposition.Offline);
        Assert.Equal(new Checkpoint(0, null), active.Checkpoint);
        var retry = Applied(active.Acknowledge(Ack(batch, kind: ReceiptKind.DefinitelyNotAccepted), At(2)), Disposition.RetryScheduled);
        Neutral(retry.Start(Id(201), At(32, online: false)), Disposition.Offline);
        Assert.Equal(1, retry.AttemptCount);
    }

    [Fact]
    public void DefiniteNonacceptanceHasBoundedBackoffAndThreeAttempts()
    {
        var batch = Make();
        var active = Started(batch);
        var firstReceipt = Ack(batch, kind: ReceiptKind.DefinitelyNotAccepted);
        var retry = Applied(active.Acknowledge(firstReceipt, At(2)), Disposition.RetryScheduled);
        Assert.Equal(Now.AddSeconds(32), retry.RetryAtUtc);
        Neutral(retry.Acknowledge(firstReceipt, At(3)), Disposition.Repeat);
        Neutral(retry.Start(Id(201), At(31)), Disposition.NotDue);
        Neutral(retry.Start(Id(200), At(32)), Disposition.Conflict);
        var second = Started(batch, retry, 201, 32);
        Neutral(second.Acknowledge(firstReceipt, At(33)), Disposition.Repeat);
        Neutral(second.Acknowledge(firstReceipt with { Kind = ReceiptKind.WholeBatchAccepted, AcceptedCount = 2 }, At(33)),
            Disposition.Conflict);
        var secondReceipt = Ack(batch, attempt: 2, attemptId: 201, issued: 32, receiptId: 301, recorded: 33,
            kind: ReceiptKind.DefinitelyNotAccepted);
        Neutral(second.Acknowledge(secondReceipt with { Id = firstReceipt.Id }, At(33)), Disposition.Conflict);
        var again = Applied(second.Acknowledge(secondReceipt, At(33)), Disposition.RetryScheduled);
        Assert.Equal(Now.AddSeconds(93), again.RetryAtUtc);
        Neutral(again.Start(Id(202), At(92)), Disposition.NotDue);
        var third = Started(batch, again, 202, 93);
        var last = Ack(batch, attempt: 3, attemptId: 202, issued: 93, receiptId: 302, recorded: 94,
            kind: ReceiptKind.DefinitelyNotAccepted);
        var blocked = Applied(third.Acknowledge(last, At(94)), Disposition.Exhausted);
        Assert.Equal(Stage.Blocked, blocked.Stage);
        Assert.Equal(MaximumAttempts, blocked.AttemptCount);
        Assert.Null(blocked.RetryAtUtc);
        Assert.Equal(new Checkpoint(0, null), blocked.Checkpoint);
        Neutral(blocked.Start(Id(203), At(120)), Disposition.Blocked);
        Neutral(blocked.Begin(Make(101), At(120)), Disposition.Blocked);
        Neutral(blocked.Acknowledge(last, At(120)), Disposition.Repeat);
    }

    [Fact]
    public void AcceptedSecondAttemptAdvancesOnlyThatExactBatch()
    {
        var batch = Make();
        var active = Started(batch);
        var retry = Applied(active.Acknowledge(Ack(batch, kind: ReceiptKind.DefinitelyNotAccepted), At(2)), Disposition.RetryScheduled);
        var second = Started(batch, retry, 201, 32);
        var accepted = Ack(batch, attempt: 2, attemptId: 201, issued: 32, receiptId: 301, recorded: 33);
        var completed = Applied(second.Acknowledge(accepted, At(33)), Disposition.Accepted);
        Assert.Equal(new Checkpoint(2, batch.Id), completed.Checkpoint);
        Neutral(completed.Acknowledge(accepted, At(34)), Disposition.Repeat);
        var next = Begun(Make(101, previous: completed.Checkpoint), completed, 34);
        Neutral(next.Start(Id(201), At(35)), Disposition.Conflict);
        var successor = Make(101, previous: completed.Checkpoint);
        var other = Started(successor, next, 202, 35);
        Neutral(other.Acknowledge(Ack(successor, attemptId: 202, issued: 35, receiptId: 301, recorded: 36), At(36)),
            Disposition.Conflict);
    }

    [Fact]
    public void UnknownAndMissingResultNeverPermitBlindRetry()
    {
        var batch = Make();
        var active = Started(batch);
        Neutral(active.Start(Id(201), At(100)), Disposition.Blocked);
        var unknown = Ack(batch, kind: ReceiptKind.Unknown);
        var blocked = Applied(active.Acknowledge(unknown, At(100)), Disposition.Uncertain);
        Assert.Equal(Stage.Blocked, blocked.Stage);
        Assert.Equal(new Checkpoint(0, null), blocked.Checkpoint);
        Neutral(blocked.Start(Id(201), At(101)), Disposition.Blocked);
        Neutral(blocked.Acknowledge(unknown, At(101)), Disposition.Repeat);
        Neutral(blocked.Acknowledge(unknown with { Kind = ReceiptKind.WholeBatchAccepted, AcceptedCount = 2 }, At(101)),
            Disposition.Conflict);
        Neutral(blocked.Begin(batch, At(101, Source with { Generation = 2 })), Disposition.Denied);
    }

    [Fact]
    public void TimeCannotGoBackwardOrOverflowRetryArithmetic()
    {
        var batch = Make();
        var active = Started(batch);
        Neutral(active.Start(Id(201), At()), Disposition.Denied);
        var prior = Ack(batch, kind: ReceiptKind.DefinitelyNotAccepted);
        var retry = Applied(active.Acknowledge(prior, At(2)), Disposition.RetryScheduled);
        Neutral(retry.Acknowledge(prior, At(1)), Disposition.Denied);
        Assert.Null(Progress.Create(Source, At() with { NowUtc = DateTimeOffset.MinValue }));
        Assert.Null(Progress.Create(Source, At() with { NowUtc = DateTimeOffset.MaxValue.AddSeconds(-59),
            ExpiresUtc = DateTimeOffset.MaxValue }));
    }


    [Fact]
    public void EarlierBatchAndFailedAttemptReceiptIdsCannotBeReusedAfterSuccess()
    {
        var firstBatch = Make();
        var first = Started(firstBatch);
        var failure = Ack(firstBatch, kind: ReceiptKind.DefinitelyNotAccepted);
        var retry = Applied(first.Acknowledge(failure, At(2)), Disposition.RetryScheduled);
        var secondAttempt = Started(firstBatch, retry, 201, 32);
        var success = Ack(firstBatch, attempt: 2, attemptId: 201, issued: 32, receiptId: 301, recorded: 33);
        var complete = Applied(secondAttempt.Acknowledge(success, At(33)), Disposition.Accepted);
        var secondBatch = Make(101, previous: complete.Checkpoint);
        var ready = Begun(secondBatch, complete, 34);
        Neutral(ready.Begin(firstBatch, At(34)), Disposition.Repeat);
        Neutral(ready.Start(Id(200), At(35)), Disposition.Conflict);
        var active = Started(secondBatch, ready, 202, 35);
        var nextReceipt = Ack(secondBatch, attemptId: 202, issued: 35, receiptId: 302, recorded: 36);
        Neutral(active.Acknowledge(nextReceipt with { Id = failure.Id }, At(36)), Disposition.Conflict);
        Neutral(active.Acknowledge(nextReceipt with { Attempt = failure.Attempt }, At(36)), Disposition.Denied);
        Neutral(active.Acknowledge(failure, At(36)), Disposition.Denied);
        Assert.Equal(complete.Checkpoint, active.Checkpoint);
        var completed = Applied(active.Acknowledge(nextReceipt, At(36)), Disposition.Accepted);
        Neutral(completed.Begin(firstBatch, At(37)), Disposition.Conflict);
        Neutral(completed.Begin(Make(100, previous: completed.Checkpoint), At(37)), Disposition.Conflict);
        Neutral(completed.Acknowledge(success, At(37)), Disposition.Denied);
        var thirdBatch = Make(102, previous: completed.Checkpoint);
        var third = Begun(thirdBatch, completed, 37);
        Neutral(third.Start(Id(200), At(38)), Disposition.Conflict);
        Neutral(third.Start(Id(201), At(38)), Disposition.Conflict);
        var thirdActive = Started(thirdBatch, third, 203, 38);
        Neutral(thirdActive.Acknowledge(Ack(thirdBatch, attemptId: 203, issued: 38, receiptId: 300, recorded: 39),
            At(39)), Disposition.Conflict);
        Neutral(thirdActive.Acknowledge(Ack(thirdBatch, attemptId: 203, issued: 38, receiptId: 301, recorded: 39),
            At(39)), Disposition.Conflict);
        Assert.Equal(completed.Checkpoint, thirdActive.Checkpoint);
    }

    [Fact]
    public void BoundedRegistrationIdentityHistoryNeverEvictsOrResetsAtCapacity()
    {
        Assert.Equal(MaximumBatchIds * MaximumAttempts, MaximumAttemptIds);
        Assert.Equal(MaximumAttemptIds, MaximumReceiptIds);
        var progress = Fresh();
        var seconds = 0;
        Batch? latestBatch = null;
        Receipt? latestReceipt = null;
        for (var index = 0; index < MaximumBatchIds; index++)
        {
            var batch = Make(100 + index, count: 1, previous: progress.Checkpoint);
            progress = Begun(batch, progress, seconds);
            for (var attempt = 1; attempt <= MaximumAttempts; attempt++)
            {
                var attemptId = 5000 + index * 10 + attempt;
                var receiptId = 10000 + index * 10 + attempt;
                var issued = ++seconds;
                progress = Started(batch, progress, attemptId, issued);
                var accepted = attempt == MaximumAttempts;
                var receipt = Ack(batch, attempt, attemptId, issued, receiptId, ++seconds,
                    accepted ? ReceiptKind.WholeBatchAccepted : ReceiptKind.DefinitelyNotAccepted);
                progress = Applied(progress.Acknowledge(receipt, At(seconds)),
                    accepted ? Disposition.Accepted : Disposition.RetryScheduled);
                if (accepted)
                {
                    latestBatch = batch;
                    latestReceipt = receipt;
                    Assert.Equal(new Checkpoint(index + 1, batch.Id), progress.Checkpoint);
                }
                else seconds += attempt * 30;
            }
        }
        Assert.Equal(new Checkpoint(MaximumBatchIds, latestBatch!.Id), progress.Checkpoint);
        Assert.Equal(Stage.Idle, progress.Stage);
        Neutral(progress.Begin(latestBatch, At(seconds)), Disposition.Repeat);
        Neutral(progress.Acknowledge(latestReceipt, At(seconds)), Disposition.Repeat);
        Neutral(progress.Begin(Make(100, previous: progress.Checkpoint), At(seconds)), Disposition.Conflict);
        Neutral(progress.Begin(Make(100 + MaximumBatchIds, previous: progress.Checkpoint), At(seconds)),
            Disposition.Blocked);
        Neutral(progress.Begin(Make(100 + MaximumBatchIds, previous: progress.Checkpoint),
            At(seconds, Source with { Generation = 2 })), Disposition.Denied);
        Assert.Equal(new Checkpoint(MaximumBatchIds, latestBatch!.Id), progress.Checkpoint);
        Assert.Equal(Stage.Idle, progress.Stage);
    }

    [Fact]
    public void PublicFixtureDiagnosticsNeverExposeScopeBatchOrReceipt()
    {
        var batch = Make();
        var active = Started(batch);
        var receipt = Ack(batch);
        var result = active.Acknowledge(receipt, At(2));
        Assert.Equal("Scope", Source.ToString());
        Assert.Equal("Observation", At().ToString());
        Assert.Equal("Checkpoint", active.Checkpoint.ToString());
        Assert.Equal("Batch", batch.ToString());
        Assert.Equal("Item", batch.Items[0]!.ToString());
        Assert.Equal("Attempt", receipt.Attempt!.ToString());
        Assert.Equal("Receipt", receipt.ToString());
        Assert.Equal("Progress", active.ToString());
        Assert.Equal("Result", result.ToString());
    }
}
