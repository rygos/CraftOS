using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace CraftOS.Scheduling;

// No implementation or registration in the host. A lease must serialize the
// final synchronous consumption with loss of the exact assignment and rights.
// It must never be held across socket I/O or used as a reusable capability.
internal interface IRegionalReadAuthority
{
    IDisposable? TryEnter(RegionGeneration generation, IReadOnlyList<RegionalAddress> exact);
}

// All arguments are private operator inputs. Both processes are independently
// pinned unprivileged principals with a single dedicated shared primary group.
internal sealed record RegionalEndpoint(string Directory, RegionalPeer Client, RegionalPeer Server, ulong ServerStart)
{
    internal string SocketPath => Directory + "/region.sock";
    private string Marker => Directory + "/generation";

    // Linux x86-64 statx ABI. Do not follow any symlink in the operator path.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Metadata
    {
        [FieldOffset(0)] internal uint Mask;
        [FieldOffset(16)] internal uint Links;
        [FieldOffset(20)] internal uint Uid;
        [FieldOffset(24)] internal uint Gid;
        [FieldOffset(28)] internal ushort Mode;
        [FieldOffset(32)] internal ulong Inode;
        [FieldOffset(136)] internal uint DeviceMajor;
        [FieldOffset(140)] internal uint DeviceMinor;
        internal readonly bool Same(Metadata other) => Inode == other.Inode &&
            DeviceMajor == other.DeviceMajor && DeviceMinor == other.DeviceMinor;
    }

    [DllImport("libc", EntryPoint = "statx")]
    private static extern int Stat(int fd, string path, int flags, uint mask, out Metadata result);

    [DllImport("libc", EntryPoint = "open")]
    private static extern SafeFileHandle Open(string path, int flags);

    [DllImport("libc", EntryPoint = "flock")]
    private static extern int Lock(SafeFileHandle file, int operation);

    private static Metadata Inspect(string path, int fd = -100)
    {
        const uint mask = 0x11f; // type, mode, links, uid, gid, inode
        if (Stat(fd, path, path.Length == 0 ? 0x1000 : 0x100, mask, out var info) != 0 || (info.Mask & mask) != mask)
            throw new IOException("Missing regional endpoint.");
        return info;
    }

    private static bool ProcessMatches(RegionalPeer peer)
    {
        if (peer.Pid <= 0 || peer.Uid is 0 or 65534 or uint.MaxValue || peer.Gid is 0 or 65534 or uint.MaxValue)
            return false;
        var status = File.ReadLines($"/proc/{peer.Pid}/status").Select(row => row.Split(':', 2))
            .Where(row => row.Length == 2).ToDictionary(row => row[0], row => row[1].Trim(), StringComparer.Ordinal);
        string[] Values(string name) => status.GetValueOrDefault(name, "")
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        bool Exact(string name, uint id) => Values(name) is { Length: 4 } ids &&
            ids.All(value => value == id.ToString(CultureInfo.InvariantCulture));
        return Exact("Uid", peer.Uid) && Exact("Gid", peer.Gid) && status.ContainsKey("Groups") &&
            Values("Groups").All(g => g == peer.Gid.ToString(CultureInfo.InvariantCulture)) &&
            status.GetValueOrDefault("NoNewPrivs") == "1" &&
            new[] { "CapInh", "CapPrm", "CapEff", "CapAmb" }.All(name =>
                status.GetValueOrDefault(name) == "0000000000000000");
    }

    private bool Identities()
    {
        if (!RegionalPeer.Supported || Client.Pid != Environment.ProcessId ||
            Client.Pid == Server.Pid || Client.Uid == Server.Uid || Client.Gid != Server.Gid ||
            !ProcessMatches(Client) || !ProcessMatches(Server) || ServerStart == 0) return false;
        var stat = File.ReadAllText($"/proc/{Server.Pid}/stat");
        int end = stat.LastIndexOf(')');
        if (end < 0) return false;
        var fields = stat[(end + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return fields.Length > 19 && fields[0] is not ("Z" or "X") &&
            ulong.TryParse(fields[19], CultureInfo.InvariantCulture, out ulong start) && start == ServerStart;
    }

    private bool Owned(Metadata info, ushort mode) =>
        info.Mode == mode && info.Uid == Server.Uid && info.Gid == Server.Gid;

    private bool PrivatePath()
    {
        if (!Path.IsPathFullyQualified(Directory) || Directory != Path.GetFullPath(Directory) ||
            Directory.EndsWith('/') || Directory.Contains('\0') || Encoding.UTF8.GetByteCount(SocketPath) > 107)
            return false;
        for (string? path = Path.GetDirectoryName(Directory); path != null; path = Path.GetDirectoryName(path))
        {
            var info = Inspect(path);
            if ((info.Mode & 0xf000) != 0x4000 || (info.Uid != 0 && info.Uid != Server.Uid) ||
                ((info.Mode & 0x12) != 0 && (info.Mode & 0x200) == 0)) return false; // sticky parent only
        }
        if (!Owned(Inspect(Directory), 0x41e8)) return false; // directory 0750
        var socket = Inspect(SocketPath);
        return Owned(socket, 0xc190) && socket.Links == 1; // socket 0620
    }

    // Lock the exact inode before the operation, not during network I/O.
    // Writer invalidates the stamp under LOCK_EX before switching runtime.
    internal SafeFileHandle? TryPin(RegionGeneration generation)
    {
        if (!Identities() || !PrivatePath()) return null;
        var handle = Open(Marker, 0x80000 | 0x20000 | 0x800); // CLOEXEC, NOFOLLOW, NONBLOCK, read only
        bool accepted = false;
        try
        {
            if (handle.IsInvalid || Lock(handle, 1 | 4) != 0) return null; // LOCK_SH | LOCK_NB
            var marker = Inspect("", handle.DangerousGetHandle().ToInt32());
            if (!Owned(marker, 0x81a0) || marker.Links != 1 || !marker.Same(Inspect(Marker))) return null;
            var expected = Encoding.ASCII.GetBytes(FormattableString.Invariant(
                $"{Server.Pid}\n{ServerStart}\n{generation.Profile}\n{generation.ManifestSha256}\n{generation.Instance}\n"));
            if (expected.Length > 224) return null;
            Span<byte> data = stackalloc byte[225];
            int size = RandomAccess.Read(handle, data, 0);
            if (!data[..size].SequenceEqual(expected)) return null;
            accepted = true;
            return handle;
        }
        finally { if (!accepted) handle.Dispose(); }
    }
}

// A consumer cannot keep this view across an await or enqueue the wire DTO.
internal readonly ref struct RegionalObservation(RegionalReply reply)
{
    internal string State => reply.State;
    internal int Count => reply.Deciseconds?.Length ?? 0;
    internal int? Deciseconds(int from, int to) => reply.Deciseconds![from][to];
}

internal delegate bool ConsumeRegion(scoped RegionalObservation result);

internal sealed class RegionalClient(RegionalEndpoint endpoint, IRegionalReadAuthority authority)
{
    // Exactly one pre-authorized lookup or ordered matrix. No general discovery.
    // Only consume() may observe a reply, under BOTH guards. Never queue it,
    // retain a DTO, or use this as permission for a later display.
    internal async Task<bool> TryApply(RegionGeneration generation, IReadOnlyList<RegionalAddress> exact,
        ConsumeRegion consume, CancellationToken ct)
    {
        if (!RegionalPeer.Supported || exact.Count is < 1 or > 6) return false;
        var keys = Array.AsReadOnly(exact.ToArray());
        if (!RegionalIpc.Valid(generation) || keys.Count != exact.Count || keys.Any(item => !RegionalIpc.Valid(item)))
            return false;
        var start = Stopwatch.GetTimestamp();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var budget = TimeSpan.FromSeconds(3);
        timeout.CancelAfter(budget);
        bool Current()
        {
            ct.ThrowIfCancellationRequested();
            return !timeout.IsCancellationRequested && Stopwatch.GetElapsedTime(start) < budget;
        }
        try
        {
            using (var grant = authority.TryEnter(generation, keys))
            {
                if (grant is null || !Current()) return false;
                using var pin = endpoint.TryPin(generation);
                if (pin is null) return false;
            }
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(endpoint.SocketPath), timeout.Token);
            if (!endpoint.Server.Authenticate(socket)) return false;
            using (var grant = authority.TryEnter(generation, keys))
            {
                if (grant is null) return false;
                using var pin = endpoint.TryPin(generation);
                if (pin is null || !Current()) return false;
            }
            var reply = keys.Count == 1
                ? await RegionalIpc.Lookup(socket, endpoint.Server, generation, keys[0], timeout.Token)
                : await RegionalIpc.Matrix(socket, endpoint.Server, generation, keys, timeout.Token);
            if (reply.Generation != generation || reply.State is not ("complete" or "missing" or "ambiguous") ||
                !Current()) return false;
            using var release = authority.TryEnter(generation, keys);
            if (release is null) return false;
            using var guard = endpoint.TryPin(generation);
            return guard is not null && Current() && consume(new RegionalObservation(reply));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; }
        catch (Exception error) when (error is SocketException or IOException or UnauthorizedAccessException or
            ArgumentException or EntryPointNotFoundException or DllNotFoundException)
        {
            ct.ThrowIfCancellationRequested();
            return false;
        }
    }
}
