using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using CraftOS.Scheduling.Contracts.V1;

namespace CraftOS.Scheduling;

internal readonly record struct OsmPoint(decimal Longitude, decimal Latitude)
{
    internal string Pair => string.Create(CultureInfo.InvariantCulture, $"{Longitude:F7},{Latitude:F7}");
}

// One reviewed regional OSM extract. No file path, lookup URL or provider identity comes from a request.
internal static class OsmAddresses
{
    internal const string Profile = "monaco-2026-01";
    private const string Digest = "fd6ffdb9864af38dae1126246647f93716a7f013b1364186982b820600e12f62";
    private static readonly Lazy<ILookup<LocalAddress, OsmPoint>> Index = new(Load);

    internal static LocalAddress[] Choices => Index.Value.Where(g => g.Count() == 1).Select(g => g.Key).ToArray();
    internal static IEnumerable<OsmPoint> Find(LocalAddress key) => Index.Value[key];

    private static ILookup<LocalAddress, OsmPoint> Load()
    {
        using var resource = typeof(OsmAddresses).Assembly.GetManifestResourceStream("monaco.osm.gz")
            ?? throw new InvalidDataException();
        if (Convert.ToHexStringLower(SHA256.HashData(resource)) != Digest) throw new InvalidDataException();
        resource.Position = 0;
        using var stream = new GZipStream(resource, CompressionMode.Decompress);
        using var xml = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1_000_000
        });
        var result = new List<(LocalAddress Key, OsmPoint Point)>();
        foreach (var node in XElement.Load(xml).Elements("node"))
        {
            string? Field(string key) => (string?)node.Elements("tag")
                .SingleOrDefault(t => (string?)t.Attribute("k") == key)?.Attribute("v");
            if (Field("addr:street") is not { } street || Field("addr:postcode") is not { } code ||
                Field("addr:housenumber") is not { } number) continue;
            var point = new OsmPoint((decimal)node.Attribute("lon")!, (decimal)node.Attribute("lat")!);
            if (point.Longitude is < -180 or > 180 || point.Latitude is < -90 or > 90)
                throw new InvalidDataException();
            result.Add((new(code, street, number), point));
        }
        return result.ToLookup(p => p.Key, p => p.Point);
    }
}

// Request-local keys keep two visits distinct even when both refer to the same physical point.
internal sealed class LocalRouteSource(RouteScope scope, IReadOnlyDictionary<Guid, LocalAddress> released,
    OsrmTable table) : IRoutePlaces, IScopedTravelTimeMatrix
{
    private readonly Dictionary<Guid, OsmPoint> resolved = [];
    public RouteScope Scope => scope;

    public Task<IReadOnlyList<ResolvedPlace>?> Resolve(Guid placeRef, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!released.TryGetValue(placeRef, out var address)) return Task.FromResult<IReadOnlyList<ResolvedPlace>?>([]);
        var matches = new List<ResolvedPlace>();
        foreach (var point in OsmAddresses.Find(address).Take(2))
        {
            var key = Guid.NewGuid();
            resolved.Add(key, point);
            matches.Add(new(scope, placeRef, key));
        }
        return Task.FromResult<IReadOnlyList<ResolvedPlace>?>(matches);
    }

    public Task<MatrixReply> Read(IReadOnlyList<Guid> stopIds, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (stopIds.Count is < 2 or > 6 || stopIds.Count != resolved.Count ||
            stopIds.Count != stopIds.Distinct().Count() || !stopIds.All(resolved.ContainsKey))
            return Task.FromResult(new MatrixReply(MatrixState.Invalid));
        return table.Read(stopIds, stopIds.Select(id => resolved[id]).ToArray(), ct);
    }
}
