using System.Text.Json;
using CraftOS.Tenancy;
using CraftOS.Tenancy.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class ExportIsolationTests
{
    private static ExportSelection Grant()
    {
        var company = Guid.NewGuid();
        return new(Guid.NewGuid(), company, Guid.NewGuid(), Guid.NewGuid(), 5,
            new(company, "Montage", null, "Bremen"));
    }

    private static ExportSelection[] Others(ExportSelection current)
    {
        var other = Grant();
        return [
            current with { TenantId = other.TenantId },
            current with { CompanyId = other.CompanyId, Row = other.Row },
            current with { ActorId = other.ActorId },
            current with { MembershipId = other.MembershipId },
            current with { Revision = 6 },
            current with { Row = current.Row with { Seat = null } }
        ];
    }

    [Fact]
    public void MissingOrContradictoryBindingsCannotProduceWorkOrFiles()
    {
        var current = Grant();
        using var cache = new CompanyFileCache();
        ExportSelection[] invalid = [
            current with { TenantId = Guid.Empty }, current with { CompanyId = Guid.Empty },
            current with { ActorId = Guid.Empty }, current with { MembershipId = Guid.Empty },
            current with { Revision = 0 }, current with { Row = Grant().Row }
        ];
        foreach (var selection in invalid)
        {
            Assert.Throws<TenantException>(() => new ExportOrder(selection));
            Assert.Throws<TenantException>(() => cache.Render(selection));
        }
    }

    [Fact]
    public void ACacheHitRequiresTheSameProjectionAndAuthorization()
    {
        var current = Grant();
        using var cache = new CompanyFileCache();
        var original = cache.Render(current);
        Assert.Same(original, cache.Render(current with { }));
        foreach (var other in Others(current))
            Assert.NotSame(original, cache.Render(other));
        var firstCopy = original.Copy();
        firstCopy[0] = 0;
        Assert.NotEqual(firstCopy[0], cache.Render(current).Copy()[0]);
    }

    [Fact]
    public async Task CompletionIsDeliveredOnlyOnceToTheRightJobAndGrant()
    {
        var current = Grant();
        var job = new ExportOrder(current);
        var ready = new ExportReady(job.Id, new CompanyFile(current));
        Assert.False(job.Deliver(ready with { JobId = Guid.NewGuid() }));
        foreach (var other in Others(current))
            Assert.False(job.Deliver(new(job.Id, new CompanyFile(other))));
        Assert.False(job.Response.IsCompleted);
        Assert.True(job.Deliver(ready));
        Assert.False(job.Deliver(ready));
        Assert.Same(ready.File, await job.Response);
        var cancelled = new ExportOrder(current);
        cancelled.Cancel();
        Assert.False(cancelled.Deliver(new(cancelled.Id, ready.File)));
        Assert.True(cancelled.Response.IsCanceled);
    }

    [Fact]
    public async Task UnavailableCapacityAndCancelledOrdersCannotReturnData()
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var queue = new CompanyExportQueue();
        var selection = Grant();
        var pending = Enumerable.Range(0, 32).Select(_ => queue.Submit(selection, waiting.Token)).ToArray();
        await Assert.ThrowsAsync<TimeoutException>(() => queue.Submit(selection, waiting.Token));
        await waiting.CancelAsync();
        foreach (var task in pending)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queue.Submit(selection, waiting.Token));
    }

    [Fact]
    public async Task ConcurrentJobsHaveSeparateRecipientsAndAStoppedWorkerRefusesNewJobs()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var queue = new CompanyExportQueue();
        var worker = queue.Run(stop.Token);
        var visible = Grant();
        var hidden = Grant() with { Row = visible.Row with { Seat = null }, CompanyId = visible.CompanyId };
        try
        {
            var selections = Enumerable.Range(0, 24).Select(i => i % 2 == 0 ? visible : hidden).ToArray();
            var results = await Task.WhenAll(selections.Select(s => queue.Submit(s, stop.Token)));
            for (var i = 0; i < selections.Length; i++)
            {
                var row = JsonSerializer.Deserialize<CompanyRow>(results[i], JsonSerializerOptions.Web);
                Assert.Equal(selections[i].Row, row);
                using var json = JsonDocument.Parse(results[i]);
                Assert.Equal(i % 2 == 0, json.RootElement.TryGetProperty("seat", out _));
            }
        }
        finally
        {
            await stop.CancelAsync();
            try { await worker; }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        }
        await Assert.ThrowsAsync<TimeoutException>(() => queue.Submit(visible, TestContext.Current.CancellationToken));
    }
}
