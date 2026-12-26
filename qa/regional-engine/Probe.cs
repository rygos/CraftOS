using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using CraftOS.Scheduling;

const string root = "/tmp/region";
var mode = args[0];
var pid = Environment.ProcessId;
if ((pid == 1) != (mode == "isolated")) throw new InvalidOperationException("PID scope");
var mount = File.ReadLines("/proc/self/mountinfo").Single(x => x.Split(' ')[4] == "/tmp");
if (!mount.Split(' ')[5].Split(',').Contains("ro")) throw new InvalidOperationException("writable client volume");
if (Directory.GetDirectories("/sys/class/net").Any(p => Path.GetFileName(p) != "lo"))
    throw new InvalidOperationException("unexpected network interface");

var pin = new RegionalEndpoint(root, new RegionalPeer(pid, 32491, 32493),
    new RegionalPeer(1, 32492, 32493), ulong.Parse(args[1], CultureInfo.InvariantCulture));
var keys = new[] { "1", "2" }.Select(x => new RegionalAddress("00000", "Testort", "Testweg", x)).ToArray();
var generation = new RegionGeneration("region-test", new string('a', 64), new string(args[2].Single(), 32));
var scope = new Fixture(generation, keys.ToArray());
var client = new RegionalClient(pin, scope);

void SameObjects()
{
    var actual = new[] { root, root + "/generation", pin.SocketPath }.Select(Fixture.Identity);
    if (!actual.SequenceEqual(args.Skip(3))) throw new InvalidOperationException("volume mismatch");
}

SameObjects();
Console.WriteLine($"started {pid}");
if (Console.ReadLine() != "begin") throw new InvalidOperationException();
if (mode == "fence")
{
    // Controlled rendezvous outside the synchronous consumer.
    using (var read = pin.TryPin(generation) ?? throw new InvalidOperationException("no shared lock"))
    {
        Console.WriteLine("locked");
        if (Console.ReadLine() != "release") throw new InvalidOperationException();
    }
    Console.WriteLine("released");
    if (Console.ReadLine() != "exclusive") throw new InvalidOperationException();
}
int consumed = 0;
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
bool applied = await client.TryApply(generation, keys, result =>
{
    if (!scope.Held || result.State != "complete" || result.Count != 2 ||
        result.Deciseconds(0, 1) != 1931 || result.Deciseconds(1, 0) != 7203)
        throw new InvalidOperationException("invalid matrix or scope");
    // Independent open file description, nonblocking. No IPC or waits here.
    Fixture.AssertReadFence(root + "/generation");
    consumed++;
    return true;
}, timeout.Token);
SameObjects();
bool expected = mode is "matrix" or "fresh";
if (applied != expected || consumed != (expected ? 1 : 0) || scope.Held ||
    scope.Entries != (expected || mode == "switch" ? 3 : 1))
    throw new InvalidOperationException($"unexpected {mode} {applied} {scope.Entries}");
Console.WriteLine($"result {mode} {pid} {consumed} {scope.Entries}");

sealed class Fixture(RegionGeneration generation, RegionalAddress[] keys) : IRegionalReadAuthority, IDisposable
{
    internal bool Held { get; private set; }
    internal int Entries { get; private set; }
    public IDisposable? TryEnter(RegionGeneration current, IReadOnlyList<RegionalAddress> exact)
    {
        if (Held || generation != current || !exact.SequenceEqual(keys)) throw new InvalidOperationException();
        Entries++;
        Held = true;
        return this;
    }
    public void Dispose() => Held = false;

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    internal struct Node
    {
        [FieldOffset(32)] internal ulong Inode;
        [FieldOffset(136)] internal uint Major;
        [FieldOffset(140)] internal uint Minor;
    }

    [DllImport("libc", EntryPoint = "statx")]
    private static extern int Stat(int fd, string path, int flags, uint mask, out Node result);
    [DllImport("libc", EntryPoint = "open")]
    private static extern SafeFileHandle Open(string path, int flags);
    [DllImport("libc", EntryPoint = "flock", SetLastError = true)]
    private static extern int Lock(SafeFileHandle file, int operation);

    internal static string Identity(string path)
    {
        if (Stat(-100, path, 0x100, 0x100, out var node) != 0 || node.Inode == 0)
            throw new InvalidOperationException("missing inode");
        return $"{node.Major}:{node.Minor}:{node.Inode}";
    }

    internal static void AssertReadFence(string marker)
    {
        using var file = Open(marker, 0x80000 | 0x20000 | 0x800);
        if (file.IsInvalid || Lock(file, 2 | 4) != -1 || Marshal.GetLastPInvokeError() != 11)
            throw new InvalidOperationException("consumer without shared lock");
    }
}
