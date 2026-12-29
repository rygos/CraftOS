using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.Scheduling;
using CraftOS.Scheduling.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public class DedicatedCalendarTests
{
    [Fact]
    public void RollbackCannotEraseTheCalendarDeliveryLedger()
    {
        var migration = new CraftOS.Scheduling.Migrations.DedicatedCalendars();
        Assert.Throws<NotSupportedException>(() => _ = migration.DownOperations);
    }

    private static Dictionary<string, object> Example(bool google = true)
    {
        var row = new Dictionary<string, object>
        {
            ["tenant"] = Guid.NewGuid(), ["company"] = Guid.NewGuid(), ["owner"] = Guid.NewGuid(),
            ["connection"] = Guid.NewGuid(), ["provider"] = google ? "google" : "outlook",
            ["key"] = RandomNumberGenerator.GetBytes(32), ["clientSecret"] = CalendarProfile.Random(),
            ["calendarId"] = google ? "test123456@group.calendar.google.com" : "S4KkY-3kGbA91o1cJ03FTk=",
            ["clientId"] = google ? "test.apps.googleusercontent.com" : Guid.NewGuid().ToString("D"),
            ["origin"] = "https://calendar.example"
        };
        if (!google) row["directory"] = Guid.NewGuid();
        return row;
    }

    private static CalendarProfile[] Parse(params Dictionary<string, object>[] rows)
    {
        using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(rows));
        return CalendarProfile.Parse(stream);
    }

    [Theory]
    [InlineData(true, "calendarId", "primary")]
    [InlineData(true, "calendarId", "someone@example.test")]
    [InlineData(true, "calendarId", "../directory@group.calendar.google.com")]
    [InlineData(true, "origin", "http://calendar.example")]
    [InlineData(true, "origin", "https://127.0.0.1")]
    [InlineData(true, "origin", "https://account@calendar.example")]
    [InlineData(true, "origin", "https://calendar.example/callback")]
    [InlineData(false, "calendarId", "primary")]
    [InlineData(false, "calendarId", "abcd1234567890/other")]
    [InlineData(false, "directory", "00000000-0000-0000-0000-000000000000")]
    [InlineData(false, "clientId", "common")]
    public void RejectsOpenEndedConfiguration(bool google, string key, string value)
    {
        var row = Example(google);
        row[key] = value;
        Assert.Throws<InvalidDataException>(() => Parse(row));
    }

    [Fact]
    public void NoArbitraryHostsOrSharedKeysAcrossProviders()
    {
        var a = Example();
        var b = Example(false);
        var profiles = Parse(a, b);
        Assert.NotEqual(profiles[0].Target, profiles[1].Target);
        Assert.Throws<ModuleException>(() => profiles[0].Endpoint("graph.microsoft.com", "/v1.0/me"));
        Assert.Throws<ModuleException>(() => profiles[1].Endpoint("graph.microsoft.com", "//other.example"));
        Assert.Throws<ModuleException>(() => profiles[1].Endpoint("other.example", "/"));
        foreach (var field in new[] { "key", "clientSecret", "connection" })
        {
            var copy = new Dictionary<string, object>(b) { [field] = a[field] };
            Assert.Throws<InvalidDataException>(() => Parse(a, copy));
        }
        a["tokenEndpoint"] = "https://other.example";
        Assert.Throws<JsonException>(() => Parse(a));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ConsentIsBoundToOneOriginOneScopeAndASecretVerifier(bool google)
    {
        var p = Assert.Single(Parse(Example(google)));
        var pending = new CalendarSecrets { State = CalendarProfile.Random(), Verifier = CalendarProfile.Random() };
        var address = new Uri(CalendarWire.Authorize(p, pending));
        Assert.Equal(google ? "accounts.google.com" : "login.microsoftonline.com", address.Host);
        Assert.Equal("https", address.Scheme);
        Assert.Contains("code_challenge_method=S256", address.Query);
        Assert.Contains("state=" + pending.State, address.Query);
        Assert.Contains("scope=" + Uri.EscapeDataString(google ? p.Scope : p.Scope + " offline_access"), address.Query);
        Assert.Contains("redirect_uri=" + Uri.EscapeDataString(p.Redirect), address.Query);
        Assert.DoesNotContain(pending.Verifier!, address.Query);
        Assert.DoesNotContain(p.ClientSecret, address.Query);
        Assert.DoesNotContain(p.CalendarId, Uri.UnescapeDataString(address.Query));
    }

    [Fact]
    public void OnlyTheAuthorizedConnectionAndGenerationCanRecoverARotatedGrant()
    {
        var row = Example();
        var p = Assert.Single(Parse(row));
        var member = Guid.NewGuid();
        var generation = Guid.NewGuid();
        var access = CalendarProfile.Random();
        var grant = new CalendarSecrets { Access = access, Refresh = CalendarProfile.Random() };
        var sealedGrant = grant.Seal(p, member, generation);
        Assert.True(sealedGrant.AsSpan().IndexOf(Encoding.UTF8.GetBytes(access)) < 0);
        Assert.NotEqual(sealedGrant, grant.Seal(p, member, generation));
        Assert.Equal(access, CalendarSecrets.Open(p, member, generation, sealedGrant).Access);
        Assert.Throws<ModuleException>(() => CalendarSecrets.Open(p, Guid.NewGuid(), generation, sealedGrant));
        Assert.Throws<ModuleException>(() => CalendarSecrets.Open(p, member, Guid.NewGuid(), sealedGrant));
        row["previousKey"] = p.Key;
        row["key"] = RandomNumberGenerator.GetBytes(32);
        var next = Assert.Single(Parse(row));
        Assert.Equal(access, CalendarSecrets.Open(next, member, generation, sealedGrant).Access);
        row["connection"] = Guid.NewGuid();
        var other = Assert.Single(Parse(row));
        Assert.Throws<ModuleException>(() => CalendarSecrets.Open(other, member, generation, sealedGrant));
        sealedGrant[^1] ^= 1;
        Assert.Throws<ModuleException>(() => CalendarSecrets.Open(p, member, generation, sealedGrant));
    }

    private const string Graph = "https://graph.microsoft.com";
    private const string View = "/v1.0/me/calendars/fixed%3D/calendarView?startDateTime=2031-05-05T00%3A00%3A00Z" +
        "&endDateTime=2031-05-12T00%3A00%3A00Z&$top=128&$select=id,changeKey";

    [Fact]
    public void PreservesTheExactGraphCursorAndRejectsAnyChangeOfScope()
    {
        var next = View + "&%24skiptoken=Y2xhc3M%2B%2F%3D";
        Assert.Equal(next, CalendarPages.GraphPage(View, Graph + next));
        var link = Graph + next;
        foreach (var invalid in new[]
        {
            link.Replace("https://", "http://"), link.Replace(Graph, Graph + "@other.example"),
            link.Replace(Graph, Graph + ".example"), link.Replace("fixed", "other"),
            link.Replace("calendarView", "events"), link.Replace("2031-05-12", "2032-05-12"),
            link.Replace("id,changeKey", "id,subject"), link.Replace("$top=128", "$top=999"),
            link + "&$skip=1", link + "&$select=subject", link + "#fragment", Graph + View,
            Graph + View + "&$skip=0", Graph + View + "&$skip=abc"
        }) Assert.Throws<ProviderFailure>(() => CalendarPages.GraphPage(View, invalid));
    }

    [Fact]
    public async Task MoreThanFourPagesOrRepeatedIdsDiscardTheWholeWindow()
    {
        var calls = 0;
        Task<JsonElement> More(string path, CancellationToken ct) =>
            Task.FromResult(JsonSerializer.SerializeToElement(new { items = Array.Empty<int>(), nextPageToken = (++calls).ToString() }));
        static RemoteSlot Convert(JsonElement _) => new("same", "revision", null, null, true, false);
        var cancelled = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<ProviderFailure>(() => CalendarPages.Read("/events?f=1", More, Convert, true, cancelled));
        Assert.Equal(4, calls);
        foreach (var count in new[] { 2, 129 })
        {
            Task<JsonElement> Duplicates(string path, CancellationToken ct) =>
                Task.FromResult(JsonSerializer.SerializeToElement(new { items = new int[count] }));
            await Assert.ThrowsAsync<ProviderFailure>(() =>
                CalendarPages.Read("/events?f=1", Duplicates, Convert, true, cancelled));
        }
    }

    private static readonly DateTime Start = new(2031, 5, 5, 7, 0, 0, DateTimeKind.Utc);
    private static DeliveryStatus Pending() => new(Guid.NewGuid(), Guid.NewGuid(), 2, "pending",
        Start, Start.AddHours(1), "Europe/Berlin", null, null, null, null, null, null, null);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AbandonedWorkCannotRevealAnEarlierWindowOrLoseDeliveryKeys(bool google)
    {
        using var db = new SchedulingDbContext(new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<SchedulingDbContext>().Options);
        var session = new CalendarSession(db, Parse(Example(google)).Single(), Guid.NewGuid());
        var delivery = Pending() with { Status = "uncertain" };
        session.Deliveries[delivery.Ticket] = delivery;
        var prior = new LinkState(Guid.NewGuid(), "connected", CheckedUtc: DateTime.UtcNow.AddMinutes(-1),
            From: DateOnly.FromDateTime(Start), Busy: [new(Start, Start.AddHours(1))]);
        session.Link = prior;
        Assert.Single(session.View().Busy);
        foreach (var (until, status) in new (DateTime?, string)[]
        {
            (DateTime.UtcNow.AddMinutes(-1), "unavailable"),
            (DateTime.UtcNow.AddMinutes(1), "working"),
            (null, "unavailable")
        })
        {
            session.Link = prior with { Lease = Guid.NewGuid(), Until = until };
            var view = session.View();
            Assert.Equal(status, view.Status);
            Assert.Null(view.CheckedUtc);
            Assert.Null(view.From);
            Assert.Empty(view.Busy);
            Assert.Equal(delivery, Assert.Single(view.Deliveries));
        }
    }

    [Fact]
    public void SeparateVersionsKeepTheOriginalAndRequireTheExactManualDecision()
    {
        var slot = new RemoteSlot("external", "v1", Start, Start.AddHours(1), false, false);
        var receipt = CalendarReconciliation.Receipt(Pending(), slot);
        Assert.Equal("delivered", receipt.Status);
        Assert.Equal(receipt, CalendarReconciliation.Compare(receipt, slot));
        var external = slot with { Version = "v2" };
        var changed = CalendarReconciliation.Compare(receipt, external);
        Assert.Equal("conflict", changed.Status);
        Assert.Equal("v1", changed.Version);
        Assert.Equal("v2", changed.ExternalVersion);
        Assert.Throws<ModuleException>(() => CalendarReconciliation.Acknowledge(changed, Guid.NewGuid()));
        var reviewed = CalendarReconciliation.Acknowledge(changed, changed.Observation!.Value);
        Assert.Equal(reviewed, CalendarReconciliation.Compare(reviewed, external));
        var missing = CalendarReconciliation.Compare(reviewed, slot with { Cancelled = true, Version = null,
            Start = null, End = null });
        Assert.Equal("deleted", missing.Difference);
        Assert.NotEqual(changed.Observation, missing.Observation);
        Assert.Equal(receipt.StartUtc, missing.StartUtc);
        Assert.Equal(receipt.EndUtc, missing.EndUtc);
        Assert.Throws<ModuleException>(() => CalendarReconciliation.Acknowledge(missing, changed.Observation.Value));
    }

    [Fact]
    public void BusyIntervalsClipMergeAndExcludeBothUncertainAndKnownDeliveries()
    {
        var pending = Pending() with { Status = "uncertain" };
        var receipt = Pending() with { ExternalId = "mapped", Version = "v1", Status = "delivered" };
        static RemoteSlot Slot(string id, int a, int b) => new(id, "version", Start.AddHours(a), Start.AddHours(b),
            false, false);
        var busy = CalendarReconciliation.Busy(
        [
            Slot("A", -1, 1), Slot("B", 1, 2), Slot("C", 5, 10), Slot("mapped", 2, 4),
            Slot("c" + pending.Ticket.ToString("N"), 2, 5),
            Slot("X", 2, 4) with { Transaction = pending.Ticket.ToString("D") },
            Slot("Y", 2, 5) with { Free = true }, Slot("Z", 2, 4) with { Cancelled = true }
        ], [pending, receipt], Start, Start.AddHours(6));
        Assert.Equal([new ExternalBusy(Start, Start.AddHours(2)), new ExternalBusy(Start.AddHours(5), Start.AddHours(6))], busy);
    }
}
