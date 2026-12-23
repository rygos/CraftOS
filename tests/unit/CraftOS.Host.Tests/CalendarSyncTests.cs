using CraftOS.Scheduling;
using Xunit;

namespace CraftOS.Host.Tests;

public class CalendarSyncTests
{
    private static readonly CalendarTarget Outlook = new(Guid.NewGuid(), Guid.NewGuid(), CalendarProvider.Outlook,
        Guid.NewGuid(), Guid.NewGuid());
    private static readonly CalendarTarget Google = Outlook with
    {
        Provider = CalendarProvider.Google, Connection = Guid.NewGuid()
    };
    private static readonly CalendarSlot Slot = new(Guid.NewGuid(), 2, new(2027, 3, 28), "01:30", "Europe/Berlin", 60);

    private static CalendarRelease Allow(CalendarTarget target) => new(target, ConnectionAccess.Authorized, true, Slot);

    // Each instance represents exactly one synthetic provider connection and calendar.
    private sealed class LocalAdapter(CalendarTarget target) : ICalendarSyncAdapter
    {
        public CalendarTarget Target => target;
        internal readonly Dictionary<(Guid, long), CalendarAck> Receipts = [];
        internal int Calls { get; private set; }
        internal Func<CalendarAck, CalendarAck?> Reply { get; set; } = ack => ack;

        public CalendarAck? Exchange(CalendarTransfer transfer)
        {
            Calls++;
            var key = (transfer.Appointment, transfer.Revision);
            if (!Receipts.TryGetValue(key, out var ack))
            {
                ack = new(target, transfer, $"test-{target.Provider}-{target.Connection:N}-{Receipts.Count + 1}");
                Receipts.Add(key, ack);
            }
            return Reply(ack);
        }
    }

    [Fact]
    public void SeparateOutlookAndGoogleConnectionsKeepExactInstantsAndStableReceipts()
    {
        var outlook = new LocalAdapter(Outlook);
        var google = new LocalAdapter(Google);
        foreach (var adapter in new[] { outlook, google })
        {
            var target = adapter.Target;
            var result = CalendarSync.Run(target, Slot, Allow(target), adapter);
            Assert.Equal(CalendarSyncState.Synchronized, result.State);
            Assert.NotNull(result.ExternalId);
            Assert.StartsWith($"test-{target.Provider}-", result.ExternalId);
            Assert.Equal(result, CalendarSync.Run(target, Slot, Allow(target), adapter));
            var receipt = Assert.Single(adapter.Receipts.Values);
            Assert.Equal(result.ExternalId, receipt.ExternalId);
            var start = new DateTime(2027, 3, 28, 0, 30, 0, DateTimeKind.Utc);
            Assert.Equal(new CalendarTransfer(Slot.Appointment, 2, start, start.AddHours(1), "Europe/Berlin"),
                receipt.Transfer);
        }
        Assert.NotEqual(Assert.Single(outlook.Receipts.Values).ExternalId, Assert.Single(google.Receipts.Values).ExternalId);
    }

    [Fact]
    public void RevocationOrMissingReleaseStopsEvenAnIdenticalReplayBeforeExchange()
    {
        var adapter = new LocalAdapter(Outlook);
        var allowed = Allow(Outlook);
        Assert.Equal(CalendarSyncState.Synchronized, CalendarSync.Run(Outlook, Slot, allowed, adapter).State);

        void Denied(CalendarRelease release, CalendarSyncState reason) =>
            Assert.Equal(new CalendarSyncResult(reason), CalendarSync.Run(Outlook, Slot, release, adapter));

        Denied(allowed with { Access = ConnectionAccess.None }, CalendarSyncState.Unauthorized);
        Denied(allowed with { Access = ConnectionAccess.Revoked }, CalendarSyncState.Revoked);
        Denied(allowed with { CalendarReleased = false }, CalendarSyncState.CalendarNotReleased);
        Denied(allowed with { ReleasedSlot = null }, CalendarSyncState.AppointmentNotReleased);
        foreach (var other in new[] { Slot with { Appointment = Guid.NewGuid() }, Slot with { Revision = 3 },
            Slot with { Minutes = 30 }, Slot with { Zone = "UTC" }, Slot with { At = "01:45" } })
            Assert.Equal(new CalendarSyncResult(CalendarSyncState.AppointmentNotReleased),
                CalendarSync.Run(Outlook, other, allowed, adapter));
        Assert.Equal(1, adapter.Calls);
        Assert.Single(adapter.Receipts);
    }

    [Fact]
    public void ReleaseAndAdapterMustBothMatchTheWholeTarget()
    {
        var adapter = new LocalAdapter(Google);
        var denied = new CalendarSyncResult(CalendarSyncState.OutOfScope);
        foreach (var other in new[] { Google with { Tenant = Guid.NewGuid() }, Google with { Company = Guid.NewGuid() },
            Google with { Provider = CalendarProvider.Outlook }, Google with { Connection = Guid.NewGuid() },
            Google with { Calendar = Guid.NewGuid() } })
        {
            Assert.Equal(denied, CalendarSync.Run(Google, Slot, Allow(other), adapter));
            Assert.Equal(denied, CalendarSync.Run(other, Slot, Allow(other), adapter));
        }
        Assert.Equal(0, adapter.Calls);
    }

    [Fact]
    public void InvalidTargetOrTimeCannotReachAdapter()
    {
        var invalid = new CalendarSyncResult(CalendarSyncState.Invalid);
        foreach (var target in new[] { default(CalendarTarget), Google with { Provider = CalendarProvider.Unknown },
            Google with { Calendar = Guid.Empty }, Google with { Connection = Guid.Empty } })
        {
            var adapter = new LocalAdapter(target);
            Assert.Equal(invalid, CalendarSync.Run(target, Slot, Allow(target), adapter));
            Assert.Equal(0, adapter.Calls);
        }

        var outlook = new LocalAdapter(Outlook);
        foreach (var slot in new[] { Slot with { At = "02:30" }, Slot with { Day = new(2027, 10, 31), At = "02:30" },
            Slot with { Zone = "" }, Slot with { Minutes = 0 }, Slot with { Revision = 0 }, Slot with { Appointment = Guid.Empty } })
            Assert.Equal(invalid, CalendarSync.Run(Outlook, slot, Allow(Outlook) with { ReleasedSlot = slot }, outlook));
        Assert.Equal(0, outlook.Calls);
    }

    [Fact]
    public void LostReplyAndTimeoutDoNotReportSuccessAndRetryDoesNotDuplicate()
    {
        var adapter = new LocalAdapter(Google) { Reply = _ => throw new TimeoutException() };
        CalendarSyncResult Run() => CalendarSync.Run(Google, Slot, Allow(Google), adapter);
        var unavailable = new CalendarSyncResult(CalendarSyncState.Unavailable);
        Assert.Equal(unavailable, Run());
        var first = Assert.Single(adapter.Receipts.Values);
        adapter.Reply = _ => null;
        Assert.Equal(unavailable, Run());
        adapter.Reply = ack => ack;
        Assert.Equal(new CalendarSyncResult(CalendarSyncState.Synchronized, first.ExternalId), Run());
        Assert.Single(adapter.Receipts);
    }

    [Fact]
    public void UnmatchedOrIncompleteReceiptNeverReturnsAnExternalId()
    {
        void Invalid(Func<CalendarAck, CalendarAck?> reply)
        {
            var adapter = new LocalAdapter(Outlook) { Reply = reply };
            Assert.Equal(new CalendarSyncResult(CalendarSyncState.InvalidReceipt),
                CalendarSync.Run(Outlook, Slot, Allow(Outlook), adapter));
        }

        Invalid(ack => ack with { Target = Google });
        Invalid(ack => ack with { ExternalId = " " });
        Invalid(ack => ack with { Transfer = ack.Transfer with { Revision = 1 } });
        Invalid(ack => ack with { Transfer = ack.Transfer with { Zone = "UTC" } });
        Invalid(ack => ack with { Transfer = ack.Transfer with { EndUtc = ack.Transfer.EndUtc.AddTicks(1) } });
        Invalid(ack => ack with
        {
            Transfer = ack.Transfer with { StartUtc = DateTime.SpecifyKind(ack.Transfer.StartUtc, DateTimeKind.Unspecified) }
        });
    }
}
