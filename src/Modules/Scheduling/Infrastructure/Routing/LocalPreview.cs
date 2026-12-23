using CraftOS.Context;
using CraftOS.Scheduling.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class RoutePreview
{
    private bool Enabled => configuration["Routing:Profile"] == OsmAddresses.Profile;

    private Task<(Guid User, Guid Membership)> Authorize(Guid tenant, Guid company, CancellationToken ct) =>
        gate.WithActor(tenant, actor =>
        {
            if (actor.TenantId != tenant || !actor.Can("scheduling.dispatch.read") ||
                !actor.Companies.Any(c => c.Id == company)) throw Forbidden();
            return Task.FromResult((actor.UserId, actor.MembershipId));
        }, ct);

    public async Task<RouteProfile> Profile(Guid tenant, Guid company, CancellationToken ct)
    {
        await Authorize(tenant, company, ct);
        return Enabled ? new(OsmAddresses.Profile, OsmAddresses.Choices) : new(null, []);
    }

    public Task<LocalRouteResult> PreviewLocal(Guid tenant, Guid company, LocalRoute input, CancellationToken ct) =>
        PreviewLocal(tenant, company, input, OsrmTable.Local, ct);

    internal async Task<LocalRouteResult> PreviewLocal(Guid tenant, Guid company, LocalRoute input, OsrmTable table,
        CancellationToken ct)
    {
        using var revoked = new CancellationTokenSource();
        using var subscription = configuration.GetReloadToken().RegisterChangeCallback(
            _ => revoked.Cancel(), null);
        var actor = await Authorize(tenant, company, ct);
        if (!Enabled) throw Unavailable();
        if (input?.Stops is not { Length: >= 2 and <= 6 } entries ||
            entries.Any(e => e?.Window is null || e.Address is not
                { Postcode.Length: > 0 and <= 12, Street.Length: > 0 and <= 120, HouseNumber.Length: > 0 and <= 16 }))
            throw Invalid();

        var (ids, stops) = Windows(input.Day, entries.Select(e => e.Window!).ToArray());
        var scope = new RouteScope(tenant, company, Guid.NewGuid());
        var references = stops.Select(s => new ReleasedStop(s.Id, Guid.NewGuid())).ToArray();
        var addresses = references.Select((r, i) => (r.PlaceRef, Address: entries[i].Address!))
            .ToDictionary(p => p.PlaceRef, p => p.Address);
        var release = new RouteRelease(scope, references, revoked.Token);
        var source = new LocalRouteSource(scope, addresses, table);
        var result = await PlaceRouting.Find(scope, stops, release, source, source, ct);

        // No external I/O while holding a membership transaction. Recheck before releasing any result.
        if (actor != await Authorize(tenant, company, ct)) throw Forbidden();
        ct.ThrowIfCancellationRequested();
        if (!Enabled || revoked.IsCancellationRequested) throw Unavailable();
        var state = result.State switch
        {
            MatrixState.Complete => "complete",
            MatrixState.Missing => "missing",
            MatrixState.Invalid => "invalid",
            _ => "unavailable"
        };
        if (result.Plan is not { } plan) return new(OsmAddresses.Profile, state, null);
        static decimal Seconds(TimeSpan value) => (decimal)value.Ticks / TimeSpan.TicksPerSecond;
        var labels = ids.ToDictionary(pair => pair.Value, pair => pair.Key);
        var visits = plan.Visits.Select(v => new LocalVisit(labels[v.Id], v.StartUtc, v.EndUtc,
            Seconds(v.TravelFromPrevious), Seconds(v.Wait))).ToArray();
        return new(OsmAddresses.Profile, state, new(visits, Seconds(plan.Travel), visits.Sum(v => v.WaitSeconds)));
    }
}
