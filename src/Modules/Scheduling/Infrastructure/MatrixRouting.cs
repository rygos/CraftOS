namespace CraftOS.Scheduling;

internal enum LegKind { Missing, Available, Unreachable, Estimated }
internal readonly record struct TravelLeg(Guid From, Guid To, LegKind Kind, TimeSpan? Duration = null);

internal enum MatrixState { Unavailable, Aborted, Missing, Invalid, Estimated, Complete }
internal readonly record struct MatrixReply(MatrixState State, IReadOnlyList<TravelLeg>? Legs = null);

// Source-scoped stop keys only. Adapters report service failures as Unavailable.
internal interface ITravelTimeMatrix
{
    Task<MatrixReply> Read(IReadOnlyList<Guid> stopIds, CancellationToken ct);
}

// Complete with no plan means a valid matrix but no feasible order.
internal readonly record struct MatrixRoute(MatrixState State, RoutePlan? Plan = null);

internal static class MatrixRouting
{
    internal static async Task<MatrixRoute> Find(RouteStop[] stops, ITravelTimeMatrix source, CancellationToken ct)
    {
        RouteSequence.ValidateStops(stops);
        if (ct.IsCancellationRequested) return new(MatrixState.Aborted);
        var snapshot = stops.ToArray();
        var ids = snapshot.Select(s => s.Id).ToArray();
        MatrixReply reply;
        try
        {
            reply = await source.Read(Array.AsReadOnly(ids), ct);
        }
        catch (OperationCanceledException)
        {
            return new(MatrixState.Aborted);
        }
        catch (TimeoutException)
        {
            return new(MatrixState.Unavailable);
        }

        if (ct.IsCancellationRequested) return new(MatrixState.Aborted);
        if (reply.State != MatrixState.Complete)
            return new(Enum.IsDefined(reply.State) ? reply.State : MatrixState.Invalid);

        int count = ids.Length * (ids.Length - 1);
        if (reply.Legs is not { } legs || legs.Count < count) return new(MatrixState.Missing);
        if (legs.Count > count) return new(MatrixState.Invalid);

        var durations = new Dictionary<(Guid, Guid), TimeSpan?>();
        foreach (var leg in legs)
        {
            if (leg.From == leg.To || !ids.Contains(leg.From) || !ids.Contains(leg.To) ||
                !durations.TryAdd((leg.From, leg.To), leg.Duration)) return new(MatrixState.Invalid);
            if (leg.Kind == LegKind.Missing) return new(MatrixState.Missing);
            if (leg.Kind == LegKind.Estimated) return new(MatrixState.Estimated);
            if (leg.Kind == LegKind.Unreachable && leg.Duration is null) continue;
            if (leg.Kind != LegKind.Available || leg.Duration < TimeSpan.Zero) return new(MatrixState.Invalid);
            if (leg.Duration is null) return new(MatrixState.Missing);
        }

        return new(MatrixState.Complete, RouteSequence.Find(snapshot, durations));
    }
}
