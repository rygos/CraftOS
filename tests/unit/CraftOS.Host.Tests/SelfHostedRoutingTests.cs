using System.Net;
using System.Text;
using CraftOS.Context;
using CraftOS.Scheduling;
using CraftOS.Scheduling.Contracts.V1;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class SelfHostedRoutingTests
{
    private static readonly Guid Tenant = Guid.NewGuid(), Company = Guid.NewGuid();
    private static readonly LocalStop A = new(new("A", "08:00", "08:30", 15),
        new("98000", "Place du Campanin", "3"));
    private static readonly LocalStop B = new(new("B", "08:30", "09:45", 15),
        new("98000", "Avenue du Port", "11"));
    private static readonly LocalStop C = new(new("C", "08:30", "09:45", 15),
        new("98000", "Route de la Piscine", "54"));
    private static readonly LocalRoute Route = new(new(2031, 4, 17), [A, B, C]);
    private const string Table = """{"code":"Ok","durations":[[0,195.1,116.6],[159.7,0,44.8],[229.9,121.2,0]]}""";
    private const string Pair = """{"code":"Ok","durations":[[0,5],[6,0]]}""";

    private sealed class Gate : ITenantGate
    {
        public Guid Membership = Guid.NewGuid();
        public bool Allowed = true;
        private readonly Guid user = Guid.NewGuid();

        public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return action(new ModuleActor(Tenant, user, Membership, false,
                Allowed ? new HashSet<string> { "scheduling.dispatch.read" } : new HashSet<string>(),
                [new(Company, "Test")]));
        }
    }

    private sealed class Settings : IConfiguration, IDisposable
    {
        public string? Profile = OsmAddresses.Profile;
        public readonly CancellationTokenSource Reload = new();
        public string? this[string key]
        {
            get => key == "Routing:Profile" ? Profile : null;
            set => throw new NotSupportedException();
        }
        public IEnumerable<IConfigurationSection> GetChildren() => [];
        public IChangeToken GetReloadToken() => new CancellationChangeToken(Reload.Token);
        public IConfigurationSection GetSection(string key) => throw new NotSupportedException();
        public void Dispose() => Reload.Dispose();
    }

    private sealed class Network(Func<CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public List<string> Calls { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Null(request.Content);
            Assert.Empty(request.Headers);
            Calls.Add(request.RequestUri!.AbsoluteUri);
            return send(ct);
        }
    }

    private static Task<HttpResponseMessage> Json(string json) =>
        Task.FromResult(new HttpResponseMessage { Content = new StringContent(json, Encoding.UTF8, "application/json") });

    private static OsrmTable Service(HttpClient client) => new(client, TimeSpan.FromSeconds(2));

    [Fact]
    public async Task DirectedDecisecondsAndWaitsComeFromOneMinimalCoordinateOnlyCall()
    {
        using var settings = new Settings();
        var preview = new RoutePreview(new Gate(), settings);
        var profile = await preview.Profile(Tenant, Company, TestContext.Current.CancellationToken);
        Assert.Equal("monaco-2026-01", profile.Version);
        Assert.Equal([A.Address, B.Address, C.Address], profile.Addresses);
        var network = new Network(_ => Json(Table));
        using var client = new HttpClient(network);
        var result = await preview.PreviewLocal(Tenant, Company, Route, Service(client),
            TestContext.Current.CancellationToken);
        Assert.Equal("http://127.0.0.1:5318/table/v1/driving/7.4179062,43.7279703;7.4216832,43.7323914;" +
            "7.4215683,43.7351727?annotations=duration&radiuses=60;60;60&skip_waypoints=true&generate_hints=false",
            Assert.Single(network.Calls));
        Assert.Equal("complete", result.State);
        var plan = Assert.IsType<LocalItinerary>(result.Plan);
        Assert.Equal("ACB", string.Concat(plan.Visits.Select(v => v.Stop)));
        Assert.Equal(237.8m, plan.TravelSeconds);
        Assert.Equal(783.4m, plan.WaitSeconds);
        Assert.Equal(new DateTimeOffset(2031, 4, 17, 6, 47, 1, 200, TimeSpan.Zero), plan.Visits.Last().StartUtc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://invalid.example")]
    [InlineData("monaco-2026-01/../other")]
    public async Task OnlyTheExactServerProfileCanActivateRouting(string? profile)
    {
        using var settings = new Settings { Profile = profile };
        var service = new RoutePreview(new Gate(), settings);
        var ct = TestContext.Current.CancellationToken;
        Assert.Empty((await service.Profile(Tenant, Company, ct)).Addresses);
        var error = await Assert.ThrowsAsync<ModuleException>(() => service.PreviewLocal(Tenant, Company, Route, ct));
        Assert.Equal(Failure.Unavailable, error.Failure);
    }

    [Fact]
    public async Task NoDisclosureForWrongScopeMissingAmbiguousOrInvalidStops()
    {
        using var settings = new Settings();
        var gate = new Gate();
        var service = new RoutePreview(gate, settings);
        var network = new Network(_ => Json(Table));
        using var client = new HttpClient(network);
        var ct = TestContext.Current.CancellationToken;
        Task<LocalRouteResult> Call(LocalStop last) =>
            service.PreviewLocal(Tenant, Company, Route with { Stops = [A, last] }, Service(client), ct);
        foreach (var (tenant, company) in new[] { (Guid.NewGuid(), Company), (Tenant, Guid.NewGuid()) })
            Assert.Equal(Failure.Forbidden, (await Assert.ThrowsAsync<ModuleException>(() =>
                service.PreviewLocal(tenant, company, Route, Service(client), ct))).Failure);
        Assert.Equal("missing", (await Call(B with { Address = new("98000", "Avenue du Port", "999") })).State);
        Assert.Equal("invalid", (await Call(B with { Address = new("98000", "Avenue d'Ostende", "12") })).State);
        Assert.Equal(Failure.Invalid, (await Assert.ThrowsAsync<ModuleException>(() => Call(A))).Failure);
        gate.Allowed = false;
        Assert.Equal(Failure.Forbidden, (await Assert.ThrowsAsync<ModuleException>(() => Call(B))).Failure);
        Assert.Empty(network.Calls);
    }

    [Theory]
    [InlineData("""{"code":"Ok","durations":[[0,0],[6,0]]}""")]
    [InlineData("""{"code":"Ok","durations":[[0,5],[6,1]]}""")]
    [InlineData("""{"code":"Ok","durations":[[0,-1],[6,0]]}""")]
    [InlineData("""{"code":"Ok","durations":[[0,1.001],[6,0]]}""")]
    [InlineData("""{"code":"Ok","durations":[[0,86401],[6,0]]}""")]
    [InlineData("""{"code":"Ok","durations":[[0,5],[6]]}""")]
    [InlineData("""{"code":"Ok","durations":[[0,5],[6,0]],"fallback_speed_cells":[[0,1]]}""")]
    [InlineData("""{"code":"NoTable","durations":[[0,5],[6,0]]}""")]
    [InlineData("""{"code":"Fail","code":"Ok","durations":[[0,5],[6,0]]}""")]
    [InlineData("{")]
    public async Task NeverShowsAnEstimatedMalformedOrIncompleteTable(string json)
    {
        using var settings = new Settings();
        var preview = new RoutePreview(new Gate(), settings);
        using var client = new HttpClient(new Network(_ => Json(json)));
        var result = await preview.PreviewLocal(Tenant, Company, Route with { Stops = [A, B] },
            Service(client), TestContext.Current.CancellationToken);
        Assert.NotEqual("complete", result.State);
        Assert.Null(result.Plan);
    }

    [Fact]
    public async Task AnExplicitlyUnreachableDirectionDoesNotImplyZeroOrAnEstimate()
    {
        using var settings = new Settings();
        var preview = new RoutePreview(new Gate(), settings);
        using var client = new HttpClient(new Network(_ => Json(Table.Replace("116.6", "null"))));
        var result = await preview.PreviewLocal(Tenant, Company, Route, Service(client), TestContext.Current.CancellationToken);
        Assert.Equal(239.9m, result.Plan!.TravelSeconds);
        Assert.Equal("ABC", string.Concat(result.Plan.Visits.Select(v => v.Stop)));
        using var blocked = new HttpClient(new Network(_ => Json(Pair.Replace(",5]", ",null]"))));
        var none = await preview.PreviewLocal(Tenant, Company, Route with { Stops = [A, B] }, Service(blocked),
            TestContext.Current.CancellationToken);
        Assert.Equal("complete", none.State);
        Assert.Null(none.Plan);
    }

    [Fact]
    public async Task SharedPlaceNeedsAnActualZeroFromTheService()
    {
        using var settings = new Settings();
        var preview = new RoutePreview(new Gate(), settings);
        using var client = new HttpClient(new Network(_ => Json("""{"code":"Ok","durations":[[0,0],[0,0]]}""")));
        var same = Route with { Stops = [A, B with { Address = A.Address }] };
        Assert.Equal(0m, (await preview.PreviewLocal(Tenant, Company, same, Service(client),
            TestContext.Current.CancellationToken)).Plan!.TravelSeconds);
        using var bad = new HttpClient(new Network(_ => Json(Pair)));
        Assert.Null((await preview.PreviewLocal(Tenant, Company, same, Service(bad),
            TestContext.Current.CancellationToken)).Plan);
    }

    [Fact]
    public async Task ServerErrorTimeoutAndRedirectDoNotReturnTheLastProposal()
    {
        using var settings = new Settings();
        var preview = new RoutePreview(new Gate(), settings);
        var network = new Network(async ct =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return await Json(Table);
        });
        using var client = new HttpClient(network);
        var result = await preview.PreviewLocal(Tenant, Company, Route, new OsrmTable(client, TimeSpan.FromMilliseconds(50)),
            TestContext.Current.CancellationToken);
        Assert.Equal("unavailable", result.State);
        Assert.Null(result.Plan);
        foreach (var response in new Network[]
        {
            new(_ => throw new HttpRequestException()),
            new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect)
                { Headers = { Location = new Uri("https://invalid.example/") } }))
        })
        {
            using var broken = new HttpClient(response);
            result = await preview.PreviewLocal(Tenant, Company, Route, Service(broken), TestContext.Current.CancellationToken);
            Assert.Equal("unavailable", result.State);
            Assert.Null(result.Plan);
            Assert.Single(response.Calls);
        }
    }

    [Fact]
    public async Task ForeignPlanningScopeOrUnissuedSourceKeyNeverGetsATable()
    {
        var scope = new RouteScope(Tenant, Company, Guid.NewGuid());
        var network = new Network(_ => Json(Pair));
        using var client = new HttpClient(network);
        var released = new Dictionary<Guid, LocalAddress> { [Guid.NewGuid()] = A.Address!, [Guid.NewGuid()] = B.Address! };
        var places = new LocalRouteSource(scope, released, Service(client));
        var foreign = new LocalRouteSource(scope with { Planning = Guid.NewGuid() }, released, Service(client));
        var ct = TestContext.Current.CancellationToken;
        var start = new DateTimeOffset(2031, 4, 17, 6, 0, 0, TimeSpan.Zero);
        var stops = released.Keys.Select(_ => new RouteStop(Guid.NewGuid(), start, start.AddHours(2),
            TimeSpan.FromMinutes(15))).ToArray();
        var release = new RouteRelease(scope, stops.Zip(released.Keys, (s, key) => new ReleasedStop(s.Id, key))
            .ToArray(), ct);
        Assert.Equal(MatrixState.Invalid, (await PlaceRouting.Find(scope, stops, release, places, foreign, ct)).State);
        var issued = new List<Guid>();
        foreach (var key in released.Keys)
            issued.Add(Assert.Single((await places.Resolve(key, ct))!).SourceStopId);
        Assert.Equal(MatrixState.Invalid, (await places.Read([issued[0], Guid.NewGuid()], ct)).State);
        Assert.Equal(MatrixState.Invalid, (await places.Read([issued[0], issued[0]], ct)).State);
        Assert.Empty(network.Calls);
    }

    [Theory]
    [InlineData("reload")]
    [InlineData("cancel")]
    [InlineData("permission")]
    [InlineData("membership")]
    public async Task DiscardsLateResponsesAfterRevocationOrAbort(string change)
    {
        using var settings = new Settings();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var gate = new Gate();
        var preview = new RoutePreview(gate, settings);
        using var client = new HttpClient(new Network(_ =>
        {
            if (change == "reload") settings.Reload.Cancel();
            if (change == "cancel") request.Cancel();
            if (change == "permission") gate.Allowed = false;
            if (change == "membership") gate.Membership = Guid.NewGuid();
            return Json(Table);
        }));
        Task<LocalRouteResult> Call() => preview.PreviewLocal(Tenant, Company, Route, Service(client), request.Token);
        if (change == "cancel")
            await Assert.ThrowsAnyAsync<OperationCanceledException>(Call);
        else
            Assert.Equal(change == "reload" ? Failure.Unavailable : Failure.Forbidden,
                (await Assert.ThrowsAsync<ModuleException>(Call)).Failure);
    }
}
