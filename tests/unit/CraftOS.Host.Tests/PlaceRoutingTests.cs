using CraftOS.Scheduling;
using Xunit;

namespace CraftOS.Host.Tests;

public class PlaceRoutingTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static TimeSpan Minutes(int n) => TimeSpan.FromMinutes(n);
    private static readonly RouteScope Scope = new(Id(10), Id(11), Id(12));
    private static readonly DateTimeOffset Eight = new(2031, 4, 17, 8, 0, 0, TimeSpan.FromHours(2));
    private static DateTimeOffset Utc(int minute) => Eight.ToUniversalTime().AddMinutes(minute);
    private static readonly RouteStop A = new(Id(1), Eight, Eight.AddMinutes(30), Minutes(15));
    private static readonly RouteStop B = new(Id(2), Eight.AddMinutes(30), Eight.AddMinutes(105), Minutes(15));
    private static readonly RouteStop C = B with { Id = Id(3) };
    private static readonly RouteRelease Release = new(Scope,
        [new(A.Id, Id(21)), new(B.Id, Id(22)), new(C.Id, Id(23)), new(Id(4), Id(24))], default);

    // Source IDs deliberately sort in reverse order. Only these keys reach the matrix.
    private static readonly Guid X = Id(33), Y = Id(32), Z = Id(31);
    private static readonly TravelLeg[] Legs =
    [
        new(X, Y, LegKind.Available, Minutes(30)), new(X, Z, LegKind.Available, Minutes(5)),
        new(Y, X, LegKind.Available, Minutes(25)), new(Y, Z, LegKind.Available, Minutes(20)),
        new(Z, X, LegKind.Available, Minutes(25)), new(Z, Y, LegKind.Available, Minutes(10))
    ];

    private sealed class Places : IRoutePlaces
    {
        private static readonly Dictionary<Guid, Guid> Ids = new() { [Id(21)] = X, [Id(22)] = Y, [Id(23)] = Z };
        public RouteScope Scope { get; set; } = PlaceRoutingTests.Scope;
        internal readonly List<Guid> Calls = [];
        internal Func<ResolvedPlace, IReadOnlyList<ResolvedPlace>?> Reply = place => [place];

        public Task<IReadOnlyList<ResolvedPlace>?> Resolve(Guid placeRef, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls.Add(placeRef);
            return Task.FromResult(Reply(new(Scope, placeRef, Ids[placeRef])));
        }
    }

    private sealed class Matrix : IScopedTravelTimeMatrix
    {
        public RouteScope Scope { get; set; } = PlaceRoutingTests.Scope;
        internal readonly List<Guid[]> Calls = [];
        internal Func<MatrixReply> Reply = () => new(MatrixState.Complete, Legs);

        public Task<MatrixReply> Read(IReadOnlyList<Guid> stopIds, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls.Add([.. stopIds]);
            return Task.FromResult(Reply());
        }
    }

    private readonly Places places = new();
    private readonly Matrix matrix = new();
    private Task<MatrixRoute> Find(RouteRelease? release = null, RouteStop[]? stops = null) =>
        PlaceRouting.Find(Scope, stops ?? [A, B, C], release ?? Release, places, matrix,
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task OnlyRequestedSourceKeysReachMatrixAndBothWindowsGiveExactPlans()
    {
        var result = await Find();
        Assert.Equal(new[] { Id(21), Id(22), Id(23) }, places.Calls);
        Assert.Equal(new[] { X, Y, Z }, Assert.Single(matrix.Calls));
        Assert.Equal(MatrixState.Complete, result.State);
        var first = Assert.IsType<RoutePlan>(result.Plan);
        Assert.Equal(Minutes(15), first.Travel);
        Assert.Equal(new RouteVisit[]
        {
            new(A.Id, Utc(0), Utc(15), default, default),
            new(C.Id, Utc(30), Utc(45), Minutes(5), Minutes(10)),
            new(B.Id, Utc(55), Utc(70), Minutes(10), default)
        }, first.Visits);
        Assert.All(first.Visits, visit => Assert.Equal(TimeSpan.Zero, visit.StartUtc.Offset));

        var earlier = await Find(stops: [C, B with { LatestEnd = Eight.AddHours(1) }, A]);
        Assert.Equal(new[] { Z, Y, X }, matrix.Calls[1]);
        var second = Assert.IsType<RoutePlan>(earlier.Plan);
        Assert.Equal(Minutes(50), second.Travel);
        Assert.Equal(new RouteVisit[]
        {
            new(A.Id, Utc(0), Utc(15), default, default),
            new(B.Id, Utc(45), Utc(60), Minutes(30), default),
            new(C.Id, Utc(80), Utc(95), Minutes(20), default)
        }, second.Visits);
    }

    [Fact]
    public async Task OriginalStopIdsBreakTiesAndOneTickStillChangesTheWinner()
    {
        var equal = Legs.ToArray();
        equal[0] = equal[0] with { Duration = Minutes(5) };
        equal[3] = equal[3] with { Duration = Minutes(10) };
        matrix.Reply = () => new(MatrixState.Complete, equal);
        var tied = Assert.IsType<RoutePlan>((await Find()).Plan);
        Assert.Equal(B.Id, tied.Visits[1].Id);
        equal[1] = equal[1] with { Duration = Minutes(5) - TimeSpan.FromTicks(1) };
        var shorter = Assert.IsType<RoutePlan>((await Find()).Plan);
        Assert.Equal(C.Id, shorter.Visits[1].Id);
        Assert.Equal(Minutes(15) - TimeSpan.FromTicks(1), shorter.Travel);
        Assert.Equal(Minutes(10) + TimeSpan.FromTicks(1), shorter.Visits[1].Wait);
    }

    [Fact]
    public async Task NoReferenceLeavesUntilEveryStopAndBothSourcesAreInScope()
    {
        var invalid = new MatrixRoute(MatrixState.Invalid);
        foreach (var foreign in new[] { Scope with { Tenant = Id(50) }, Scope with { Company = Id(51) },
                     Scope with { Planning = Id(52) } })
        {
            Assert.Equal(invalid, await Find(Release with { Scope = foreign }));
            places.Scope = foreign;
            Assert.Equal(invalid, await Find());
            places.Scope = Scope;
            matrix.Scope = foreign;
            Assert.Equal(invalid, await Find());
            matrix.Scope = Scope;
        }
        var empty = Scope with { Planning = Guid.Empty };
        places.Scope = matrix.Scope = empty;
        Assert.Equal(invalid, await PlaceRouting.Find(empty, [A, B, C], Release with { Scope = empty },
            places, matrix, TestContext.Current.CancellationToken));
        places.Scope = matrix.Scope = Scope;
        var firstTwo = Release.Stops.Take(2).ToArray();
        Assert.Equal(invalid, await Find(Release with { Stops = firstTwo }));
        Assert.Equal(invalid, await Find(Release with { Stops = [.. Release.Stops, new(C.Id, Id(25))] }));
        Assert.Equal(invalid, await Find(Release with { Stops = [.. firstTwo, new(C.Id, Guid.Empty)] }));
        Assert.Equal(invalid, await Find(Release with { Stops = [.. firstTwo, new(C.Id, Id(22))] }));
        Assert.Empty(places.Calls);
        Assert.Empty(matrix.Calls);
    }

    [Fact]
    public async Task ChangingScopeWhileResolvingOrReadingInvalidatesTheReply()
    {
        var other = Scope with { Planning = Id(51) };
        places.Reply = p =>
        {
            places.Scope = other;
            return [p];
        };
        Assert.Equal(new MatrixRoute(MatrixState.Invalid), await Find());
        Assert.Single(places.Calls);
        Assert.Empty(matrix.Calls);
        places.Scope = Scope;
        places.Reply = p => [p];
        matrix.Reply = () =>
        {
            matrix.Scope = other;
            return new(MatrixState.Complete, Legs);
        };
        Assert.Equal(new MatrixRoute(MatrixState.Invalid), await Find());
        Assert.Single(matrix.Calls);
    }

    [Fact]
    public async Task UnknownAmbiguousOrMismatchedPlacesNeverReachTheMatrix()
    {
        places.Reply = _ => null;
        Assert.Equal(new MatrixRoute(MatrixState.Unavailable), await Find());
        places.Reply = _ => [];
        Assert.Equal(new MatrixRoute(MatrixState.Missing), await Find());
        var invalid = new MatrixRoute(MatrixState.Invalid);
        places.Reply = p => [p, p with { SourceStopId = Id(99) }];
        Assert.Equal(invalid, await Find());
        places.Reply = p => [p with { Scope = Scope with { Company = Id(88) } }];
        Assert.Equal(invalid, await Find());
        places.Reply = p => [p with { PlaceRef = Id(24) }];
        Assert.Equal(invalid, await Find());
        places.Reply = p => [p with { SourceStopId = Guid.Empty }];
        Assert.Equal(invalid, await Find());
        places.Reply = p => [p with { SourceStopId = X }];
        Assert.Equal(invalid, await Find());
        Assert.Empty(matrix.Calls);
    }

    [Fact]
    public async Task UnreliableEdgesNeverGiveAPlanButUnreachableOnlyExcludesAffectedOrders()
    {
        matrix.Reply = () => new(MatrixState.Complete, Legs[..^1]);
        Assert.Equal(new MatrixRoute(MatrixState.Missing), await Find());
        var legs = Legs.ToArray();
        matrix.Reply = () => new(MatrixState.Complete, legs);
        legs[2] = Legs[2] with { Kind = LegKind.Estimated };
        Assert.Equal(new MatrixRoute(MatrixState.Estimated), await Find());
        legs[2] = Legs[2] with { From = B.Id };
        Assert.Equal(new MatrixRoute(MatrixState.Invalid), await Find());
        legs[2] = Legs[2];
        legs[1] = new(X, Z, LegKind.Unreachable);
        var alternate = Assert.IsType<RoutePlan>((await Find()).Plan);
        Assert.Equal(new[] { A.Id, B.Id, C.Id }, alternate.Visits.Select(v => v.Id));
        Assert.Equal(Minutes(50), alternate.Travel);
        legs[0] = new(X, Y, LegKind.Unreachable);
        Assert.Equal(new MatrixRoute(MatrixState.Complete), await Find());
    }

    [Fact]
    public async Task TimeoutsAndUnavailableMatrixNeverReuseAPreviousPlan()
    {
        Assert.NotNull((await Find()).Plan);
        matrix.Reply = () => new(MatrixState.Unavailable, Legs);
        var failed = new MatrixRoute(MatrixState.Unavailable);
        Assert.Equal(failed, await Find());
        matrix.Reply = () => throw new TimeoutException();
        Assert.Equal(failed, await Find());
        places.Reply = _ => throw new TimeoutException();
        Assert.Equal(failed, await Find());
        Assert.Equal(3, matrix.Calls.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevocationOrCancellationDiscardsLateRepliesAndPreventsFurtherReads(bool revoke)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var release = revoke ? Release with { Revoked = stop.Token } : Release;
        var ct = revoke ? TestContext.Current.CancellationToken : stop.Token;
        Task<MatrixRoute> Request() => PlaceRouting.Find(Scope, [A, B, C], release, places, matrix, ct);
        var aborted = new MatrixRoute(MatrixState.Aborted);
        matrix.Reply = () =>
        {
            stop.Cancel();
            return new(MatrixState.Complete, Legs);
        };
        Assert.Equal(aborted, await Request());
        Assert.Equal(aborted, await Request());
        Assert.Single(matrix.Calls);
        Assert.Equal(3, places.Calls.Count);
    }

    [Fact]
    public async Task RevokedDuringResolutionStopsBeforeNextPlace()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        places.Reply = p =>
        {
            stop.Cancel();
            return [p];
        };
        Assert.Equal(new MatrixRoute(MatrixState.Aborted), await Find(Release with { Revoked = stop.Token }));
        Assert.Single(places.Calls);
        Assert.Empty(matrix.Calls);
    }
}
