using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace CraftOS.Host.Migrator;

// Linux reference profile. Check the actual descriptors, not just path
// metadata. A FIFO cannot make the privileged reader wait indefinitely.
internal static class OperatorChannel
{
    private const int NoFollow = 0x20000, DirectoryOnly = 0x10000, CloseOnExec = 0x80000, NonBlock = 0x800;
    private const int EmptyPath = 0x1000;
    private const ushort OwnerDirectory = 0x41C0, PrivateFile = 0x8180, ReadOnlyFile = 0x8100;
    private const ushort PrivateTerminal = 0x2180;

    // Fixed Linux statx ABI, only the referenced fields.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Stat
    {
        [FieldOffset(0)] internal uint Mask;
        [FieldOffset(16)] internal uint Links;
        [FieldOffset(20)] internal uint Owner;
        [FieldOffset(28)] internal ushort Mode;
        [FieldOffset(40)] internal long Length;
    }

    [DllImport("libc")] private static extern uint geteuid();
    [DllImport("libc")] private static extern int getpgrp();
    [DllImport("libc")] private static extern int tcgetpgrp(int fd);
    [DllImport("libc")] private static extern int dup(int fd);
    [DllImport("libc")] private static extern int openat(int parent, string path, int flags);
    [DllImport("libc")] private static extern int statx(int fd, string path, int flags, uint mask, out Stat stat);
    [DllImport("libc")] private static extern int fcntl(int fd, int command);

    private static Stat Check(int fd)
    {
        const uint bits = 0x107 | 0x08; // type, mode, link count, uid and size
        if (fd < 0 || statx(fd, "", EmptyPath, bits, out var info) != 0 ||
            (info.Mask & bits) != bits || info.Owner != geteuid())
            throw new InvalidOperationException();
        return info;
    }

    internal static void RequireTerminal()
    {
        // fd 0 must be a private foreground terminal opened read/write. Neither
        // stdout nor stderr is ever a channel for a credential.
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64 ||
            geteuid() == 0 || tcgetpgrp(0) != getpgrp() || (fcntl(0, 3) & 3) != 2 ||
            Check(0).Mode != PrivateTerminal)
            throw new InvalidOperationException();
    }

    internal static void Deliver(string code, DateTime expires)
    {
        RequireTerminal();
        using var target = new SafeFileHandle(dup(0), true);
        using var output = new FileStream(target, FileAccess.Write);
        byte[] line = Encoding.UTF8.GetBytes($"CraftOS · Aktivierung bis {expires:O} · nur einmal sichtbar\n{code}\n");
        try { output.Write(line); output.Flush(); }
        finally { CryptographicOperations.ZeroMemory(line); }
    }

    internal static byte[] ReadPrivate(string variable) => ReadPath(Environment.GetEnvironmentVariable(variable));

    internal static byte[] ReadPath(string? path)
    {
        if (path is null || !Path.IsPathFullyQualified(path) || path != Path.GetFullPath(path))
            throw new InvalidOperationException();
        var parts = path.Split('/');
        if (parts.Length < 3 || parts.Skip(1).Any(string.IsNullOrEmpty)) throw new InvalidOperationException();
        using var root = new SafeFileHandle(openat(-100, "/", DirectoryOnly | CloseOnExec), true);
        var parent = root;
        try
        {
            foreach (var part in parts[1..^1])
            {
                var next = new SafeFileHandle(openat((int)parent.DangerousGetHandle(), part,
                    DirectoryOnly | NoFollow | CloseOnExec), true);
                parent.Dispose();
                parent = next;
                if (parent.IsInvalid) throw new InvalidOperationException();
            }
            var directory = (int)parent.DangerousGetHandle();
            if (Check(directory).Mode != OwnerDirectory) throw new InvalidOperationException();
            using var handle = new SafeFileHandle(openat(directory, parts[^1], NonBlock | NoFollow | CloseOnExec), true);
            var stat = Check((int)handle.DangerousGetHandle());
            if (stat.Mode is not (PrivateFile or ReadOnlyFile) || stat.Links != 1 || stat.Length is < 2 or > 8192)
                throw new InvalidOperationException();
            using var stream = new FileStream(handle, FileAccess.Read);
            var data = new byte[stat.Length];
            stream.ReadExactly(data);
            if (stream.ReadByte() != -1) throw new InvalidOperationException();
            return data;
        }
        finally { parent.Dispose(); }
    }
}
