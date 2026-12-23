namespace CraftOS.Scheduling;

internal readonly record struct RouteScope(Guid Tenant, Guid Company, Guid Planning);
internal readonly record struct ReleasedStop(Guid StopId, Guid PlaceRef);

// A trusted release for one planning scope. Revocation also cancels in-flight reads.
internal sealed record RouteRelease(RouteScope Scope, IReadOnlyList<ReleasedStop> Stops, CancellationToken Revoked);
internal readonly record struct ResolvedPlace(RouteScope Scope, Guid PlaceRef, Guid SourceStopId);

internal interface IRoutePlaces
{
    RouteScope Scope { get; }
    // Null means unavailable. An empty response means no match.
    Task<IReadOnlyList<ResolvedPlace>?> Resolve(Guid placeRef, CancellationToken ct);
}

internal interface IScopedTravelTimeMatrix : ITravelTimeMatrix
{
    RouteScope Scope { get; }
}

internal static class PlaceRouting
{
    internal static async Task<MatrixRoute> Find(RouteScope scope, RouteStop[] stops, RouteRelease release,
        IRoutePlaces places, IScopedTravelTimeMatrix matrix, CancellationToken ct)
    {
        if (scope.Tenant == Guid.Empty || scope.Company == Guid.Empty || scope.Planning == Guid.Empty ||
            scope != release.Scope || release.Stops is null || scope != places.Scope || scope != matrix.Scope)
            return new(MatrixState.Invalid);

        using var request = CancellationTokenSource.CreateLinkedTokenSource(ct, release.Revoked);
        var source = new PlaceMatrix(scope, release.Stops, places, matrix);
        var result = await MatrixRouting.Find(stops, source, request.Token);
        if (request.IsCancellationRequested) return new(MatrixState.Aborted);
        return places.Scope == scope && matrix.Scope == scope ? result : new(MatrixState.Invalid);
    }

    private sealed class PlaceMatrix(RouteScope scope, IReadOnlyList<ReleasedStop> released,
        IRoutePlaces places, IScopedTravelTimeMatrix matrix) : ITravelTimeMatrix
    {
        public async Task<MatrixReply> Read(IReadOnlyList<Guid> stopIds, CancellationToken ct)
        {
            // Check the entire request before disclosing even the first reference.
            var references = new List<Guid>();
            foreach (var id in stopIds)
            {
                var matches = released.Where(s => s.StopId == id).Take(2).ToArray();
                if (matches is not [var stop] || stop.PlaceRef == Guid.Empty || references.Contains(stop.PlaceRef))
                    return new(MatrixState.Invalid);
                references.Add(stop.PlaceRef);
            }

            var sourceIds = new List<Guid>();
            var original = new Dictionary<Guid, Guid>();
            for (int i = 0; i < references.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (places.Scope != scope) return new(MatrixState.Invalid);
                var reply = await places.Resolve(references[i], ct);
                ct.ThrowIfCancellationRequested();
                if (reply is null) return new(MatrixState.Unavailable);
                if (reply.Count == 0) return new(MatrixState.Missing);
                if (reply is not [var match] || match.Scope != scope || match.PlaceRef != references[i] ||
                    match.SourceStopId == Guid.Empty || !original.TryAdd(match.SourceStopId, stopIds[i]))
                    return new(MatrixState.Invalid);
                sourceIds.Add(match.SourceStopId);
            }

            ct.ThrowIfCancellationRequested();
            if (places.Scope != scope || matrix.Scope != scope) return new(MatrixState.Invalid);
            var response = await matrix.Read(sourceIds.AsReadOnly(), ct);
            ct.ThrowIfCancellationRequested();
            if (response.State != MatrixState.Complete || response.Legs is null) return response;

            // Keep the existing optimizer's tie order and output in the original stop IDs.
            var legs = new List<TravelLeg>();
            foreach (var leg in response.Legs)
            {
                if (!original.TryGetValue(leg.From, out var from) || !original.TryGetValue(leg.To, out var to))
                    return new(MatrixState.Invalid);
                legs.Add(leg with { From = from, To = to });
            }
            return new(MatrixState.Complete, legs);
        }
    }
}
