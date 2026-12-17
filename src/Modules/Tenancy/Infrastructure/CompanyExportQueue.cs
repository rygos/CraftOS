using System.Text.Json;
using System.Threading.Channels;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.Extensions.Caching.Memory;

namespace CraftOS.Tenancy;

// Created after the membership, company and field checks, while the tenant is locked for reading.
internal sealed record ExportSelection(Guid TenantId, Guid CompanyId, Guid ActorId, Guid MembershipId,
    long Revision, CompanyRow Row)
{
    internal void Validate()
    {
        if (TenantId == Guid.Empty || ActorId == Guid.Empty || MembershipId == Guid.Empty ||
            CompanyId == Guid.Empty || Row.Id != CompanyId || Revision < 1)
            throw new TenantException(Reason.Forbidden);
    }
}

internal sealed class CompanyFile
{
    internal ExportSelection Selection { get; }
    private readonly byte[] content;

    internal CompanyFile(ExportSelection selection)
    {
        selection.Validate();
        Selection = selection;
        content = JsonSerializer.SerializeToUtf8Bytes(selection.Row, JsonSerializerOptions.Web);
    }

    internal byte[] Copy() => content.ToArray();
}

internal sealed record ExportReady(Guid JobId, CompanyFile File);

internal sealed class ExportOrder
{
    private readonly TaskCompletionSource<CompanyFile> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Guid Id { get; } = Guid.NewGuid();
    internal ExportSelection Selection { get; }
    internal Task<CompanyFile> Response => response.Task;

    internal ExportOrder(ExportSelection selection)
    {
        selection.Validate();
        Selection = selection;
    }

    internal bool Deliver(ExportReady ready) =>
        ready.JobId == Id && ready.File.Selection == Selection && response.TrySetResult(ready.File);

    internal void Cancel() => response.TrySetCanceled();
}

internal sealed class CompanyFileCache : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 64 });

    internal CompanyFile Render(ExportSelection selection)
    {
        selection.Validate();
        if (cache.TryGetValue<CompanyFile>(selection, out var file) && file?.Selection == selection) return file;
        var created = new CompanyFile(selection);
        cache.Set(selection, created, new MemoryCacheEntryOptions
        {
            Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(15)
        });
        return created;
    }

    public void Dispose() => cache.Dispose();
}

public sealed class CompanyExportQueue
{
    // One bounded, request-bound queue. No principal, bearer token, DbContext or arbitrary callback crosses it.
    private readonly Channel<ExportOrder> queue = Channel.CreateBounded<ExportOrder>(
        new BoundedChannelOptions(32) { SingleReader = true, AllowSynchronousContinuations = false });

    internal async Task<byte[]> Submit(ExportSelection selection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var order = new ExportOrder(selection);
        using var registration = ct.Register(order.Cancel);
        if (!queue.Writer.TryWrite(order)) throw new TimeoutException();
        try
        {
            var file = await order.Response.WaitAsync(TimeSpan.FromSeconds(3), ct);
            if (file.Selection != selection) throw new TenantException(Reason.Forbidden);
            return file.Copy();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException();
        }
        finally { order.Cancel(); }
    }

    public async Task Run(CancellationToken stopping)
    {
        using var cache = new CompanyFileCache();
        try
        {
            await foreach (var order in queue.Reader.ReadAllAsync(stopping))
            {
                if (order.Response.IsCompleted) continue;
                try
                {
                    if (!stopping.IsCancellationRequested)
                        order.Deliver(new ExportReady(order.Id, cache.Render(order.Selection)));
                }
                finally { order.Cancel(); }
            }
        }
        finally
        {
            queue.Writer.TryComplete();
            while (queue.Reader.TryRead(out var order)) order.Cancel();
        }
    }
}
