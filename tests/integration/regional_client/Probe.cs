// Disposable development fixture. No host, credentials or persisted addresses.
using System.Diagnostics;
using System.Globalization;
using CraftOS.Scheduling;

var mode = args[0];
var peer = new RegionalPeer(int.Parse(args[2], CultureInfo.InvariantCulture), 32492, 32493);
var endpoint = new RegionalEndpoint(args[1], new RegionalPeer(Environment.ProcessId, 32491, 32493),
    peer, ulong.Parse(args[3], CultureInfo.InvariantCulture));
var expected = new RegionGeneration("region-test", new string('a', 64), new string('b', 32));
var one = new RegionalAddress("00000", "Testort", "Testweg", "1");
RegionalAddress[] keys = mode == "matrix" ? [one, one with { HouseNumber = "2" }] : [one];
var authority = new SyntheticScope(expected, keys.ToArray(), mode);
var client = new RegionalClient(endpoint, authority);
var before = Directory.GetFiles("/proc/self/fd", "*").Where(IsDevice).Count();
int consumed = 0;
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(7));
var start = Stopwatch.GetTimestamp();
bool applied = await client.TryApply(expected, keys, result =>
{
    if (!authority.Held || result.State != "complete") throw new InvalidOperationException("No authority");
    if (mode == "matrix" && (result.Count != 2 || result.Deciseconds(0, 1) != 1931 ||
        result.Deciseconds(1, 0) != 7203)) throw new InvalidOperationException("Incorrect matrix");
    consumed++;
    return true;
}, timeout.Token);
var elapsed = Stopwatch.GetElapsedTime(start);
bool success = mode is "lookup" or "matrix" or "split";
if (applied != success || consumed != (success ? 1 : 0) || authority.Held ||
    (mode == "revoked" && !authority.Revoked) ||
    (mode == "deadline" && (elapsed.TotalSeconds < 2.5 || elapsed.TotalSeconds > 5)))
    throw new InvalidOperationException($"Unexpected result {mode}, applied={applied}, entries={authority.Entries}");
if (mode == "rights" && Directory.GetFiles("/proc/self/fd", "*").Where(IsDevice).Count() != before)
    throw new InvalidOperationException("Unexpected descriptor retained");
Console.WriteLine($"client {mode} applied={applied} entries={authority.Entries} elapsedMs={elapsed.TotalMilliseconds:F0}");

static bool IsDevice(string file) => new FileInfo(file).LinkTarget == "/dev/zero";

sealed class SyntheticScope(RegionGeneration expected, RegionalAddress[] keys, string mode) : IRegionalReadAuthority
{
    internal bool Held { get; set; }
    internal bool Revoked { get; private set; }
    internal int Entries { get; private set; }

    public IDisposable? TryEnter(RegionGeneration generation, IReadOnlyList<RegionalAddress> exact)
    {
        if (Held || generation != expected || !keys.SequenceEqual(exact)) throw new InvalidOperationException();
        Entries++;
        // Deterministic revocation at the final acquisition after the authenticated reply.
        if (mode == "revoked" && Entries == 3) Revoked = true;
        if (Revoked || mode == "denied") return null;
        Held = true;
        return new Lease(this);
    }

    private sealed class Lease(SyntheticScope scope) : IDisposable
    {
        public void Dispose() => scope.Held = false;
    }
}
