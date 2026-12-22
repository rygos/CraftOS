using CraftOS.Scheduling;
using Xunit;

namespace CraftOS.Host.Tests;

public class MatrixRoutingTests
{
    private static readonly DateTimeOffset Start = new(2031, 4, 17, 8, 0, 0, TimeSpan.Zero);
    private static readonly RouteStop A = new(new Guid(1, 0, 0, new byte[8]), Start, Start.AddMinutes(1),
        TimeSpan.FromMinutes(1));
    private static readonly RouteStop B = new(new Guid(2, 0, 0, new byte[8]), Start.AddMinutes(2), Start.AddMinutes(3),
        TimeSpan.FromMinutes(1));
    private static readonly TravelLeg AB = new(A.Id, B.Id, LegKind.Available, TimeSpan.FromSeconds(60));
    private static readonly TravelLeg BA = new(B.Id, A.Id, LegKind.Unreachable);

    private sealed class Synthetic(Func<CancellationToken, Task<MatrixReply>> read) : ITravelTimeMatrix
    {
        public Task<MatrixReply> Read(IReadOnlyList<Guid> stopIds, CancellationToken ct)
        {
            Assert.Equal(new[] { A.Id, B.Id }, stopIds);
            return read(ct);
        }
    }

    private static Task<MatrixRoute> Calculate(params TravelLeg[] legs) =>
        MatrixRouting.Find([A, B], new Synthetic(_ => Task.FromResult(new MatrixReply(MatrixState.Complete, legs))),
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task UsesExactDirectedDurationsIncludingZeroAndDistinguishesInfeasibility()
    {
        var exact = await Calculate(BA, AB);
        Assert.Equal(MatrixState.Complete, exact.State);
        Assert.Equal(TimeSpan.FromSeconds(60), Assert.IsType<RoutePlan>(exact.Plan).Travel);
        var zero = Assert.IsType<RoutePlan>((await Calculate(AB with { Duration = TimeSpan.Zero }, BA)).Plan);
        Assert.Equal(TimeSpan.Zero, zero.Travel);
        Assert.Equal(TimeSpan.FromMinutes(1), zero.Visits[1].Wait);

        var fraction = TimeSpan.FromMilliseconds(59_900);
        var shorter = Assert.IsType<RoutePlan>((await Calculate(AB with { Duration = fraction }, BA)).Plan);
        Assert.Equal(fraction, shorter.Travel);
        Assert.Equal(TimeSpan.FromMilliseconds(100), shorter.Visits[1].Wait);

        foreach (var leg in new[] { AB with { Duration = TimeSpan.FromMilliseconds(60_100) },
                     AB with { Duration = TimeSpan.FromSeconds(61) }, new TravelLeg(A.Id, B.Id, LegKind.Unreachable) })
            Assert.Equal(new MatrixRoute(MatrixState.Complete), await Calculate(leg, BA));
    }

    [Fact]
    public async Task RejectsUnreliableDataEvenInTheUnusedDirection()
    {
        var missing = new MatrixRoute(MatrixState.Missing);
        Assert.Equal(missing, await Calculate(AB));
        Assert.Equal(missing, await Calculate(AB, BA with { Kind = LegKind.Missing }));
        Assert.Equal(missing, await Calculate(AB, BA with { Kind = LegKind.Available }));
        Assert.Equal(new MatrixRoute(MatrixState.Estimated),
            await Calculate(AB, BA with { Kind = LegKind.Estimated, Duration = TimeSpan.Zero }));

        var invalid = new MatrixRoute(MatrixState.Invalid);
        Assert.Equal(invalid, await Calculate(AB, AB));
        Assert.Equal(invalid, await Calculate(AB, BA, BA));
        Assert.Equal(invalid, await Calculate(AB, BA with { To = B.Id }));
        Assert.Equal(invalid, await Calculate(AB, BA with { From = Guid.Empty }));
        Assert.Equal(invalid, await Calculate(AB, BA with { Duration = TimeSpan.Zero }));
        Assert.Equal(invalid, await Calculate(AB with { Duration = TimeSpan.FromTicks(-1) }, BA));
    }

    [Fact]
    public async Task DoesNotUseResultsFromAFailedOrAbortedSource()
    {
        var ct = TestContext.Current.CancellationToken;
        var unavailable = new MatrixRoute(MatrixState.Unavailable);
        var noReply = new Synthetic(_ => Task.FromResult(default(MatrixReply)));
        Assert.Equal(unavailable, await MatrixRouting.Find([A, B], noReply, ct));
        var failed = new Synthetic(_ => Task.FromResult(new MatrixReply(MatrixState.Unavailable, [AB, BA])));
        Assert.Equal(unavailable, await MatrixRouting.Find([A, B], failed, ct));
        var timeout = new Synthetic(_ => Task.FromException<MatrixReply>(new TimeoutException()));
        Assert.Equal(unavailable, await MatrixRouting.Find([A, B], timeout, ct));

        var aborted = new MatrixRoute(MatrixState.Aborted);
        var cancelled = new Synthetic(_ => Task.FromCanceled<MatrixReply>(new CancellationToken(true)));
        Assert.Equal(aborted, await MatrixRouting.Find([A, B], cancelled, ct));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var late = new Synthetic(token =>
        {
            Assert.Equal(request.Token, token);
            request.Cancel();
            return Task.FromResult(new MatrixReply(MatrixState.Complete, [AB, BA]));
        });
        Assert.Equal(aborted, await MatrixRouting.Find([A, B], late, request.Token));
    }

    [Fact]
    public async Task ValidatesStopsBeforeCallingTheSource()
    {
        var source = new Synthetic(_ => throw new InvalidOperationException());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            MatrixRouting.Find(new RouteStop[7], source, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            MatrixRouting.Find([A, A], source, TestContext.Current.CancellationToken));
    }
}
