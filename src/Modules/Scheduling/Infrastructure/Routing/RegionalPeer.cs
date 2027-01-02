using System.Buffers.Binary;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace CraftOS.Scheduling;

// Private Linux x86-64 transport. The expected identity is supplied out of band.
internal sealed record RegionalPeer(int Pid, uint Uid, uint Gid)
{
    internal static bool Supported => OperatingSystem.IsLinux() &&
        RuntimeInformation.ProcessArchitecture == Architecture.X64 && BitConverter.IsLittleEndian;

    private bool Matches(ReadOnlySpan<byte> data) => data.Length == 12 &&
        BinaryPrimitives.ReadInt32LittleEndian(data) == Pid &&
        BinaryPrimitives.ReadUInt32LittleEndian(data[4..]) == Uid &&
        BinaryPrimitives.ReadUInt32LittleEndian(data[8..]) == Gid;

    private static bool Allowed(uint id, string name) => id is > 0 and < uint.MaxValue and not 65534 &&
        uint.TryParse(File.ReadAllText("/proc/sys/kernel/" + name), out uint overflow) && id != overflow;

    internal bool Authenticate(Socket socket)
    {
        if (!Supported || Pid <= 0 || !Allowed(Uid, "overflowuid") || !Allowed(Gid, "overflowgid") ||
            socket.AddressFamily != AddressFamily.Unix || socket.SocketType != SocketType.Stream ||
            !socket.Connected) return false;
        // SOL_SOCKET, SO_PASSCRED before the first request. SO_PEERCRED
        // reports the process at connection time, not subsequent FD holders.
        socket.SetRawSocketOption(1, 16, BitConverter.GetBytes(1));
        Span<byte> credentials = stackalloc byte[12];
        return socket.GetRawSocketOption(1, 17, credentials) == credentials.Length && Matches(credentials);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Vector { internal nint Data; internal nuint Length; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        internal nint Name;
        internal uint NameLength;
        internal nint Vectors;
        internal nuint Count;
        internal nint Control;
        internal nuint Length;
        internal int Flags;
    }

    [DllImport("libc", EntryPoint = "recvmsg", SetLastError = true)]
    private static extern nint ReceiveMessage(SafeSocketHandle socket, ref Message message, int flags);

    // MSG_DONTWAIT keeps the cancellation/deadline independent of progress.
    // Never let an unexpected descriptor survive the call or cross exec.
    private int Receive(Socket socket, byte[] data, int offset)
    {
        const int controlSize = 32; // CMSG_SPACE(sizeof(struct ucred))
        int remaining = data.Length - offset;
        nint buffer = Marshal.AllocHGlobal(16 + controlSize + remaining);
        try
        {
            var vector = new Vector { Data = buffer + 16 + controlSize, Length = (nuint)remaining };
            Marshal.StructureToPtr(vector, buffer, false);
            var message = new Message { Vectors = buffer, Count = 1, Control = buffer + 16, Length = controlSize };
            nint count = ReceiveMessage(socket.SafeHandle, ref message, 0x40000000 | 0x40);
            if (count < 0)
            {
                if (Marshal.GetLastPInvokeError() is 11 or 4) return -1; // EAGAIN or EINTR
                throw new IOException("Regional receive failed.");
            }
            // At most one non-empty control record fits in this buffer.
            var control = message.Control;
            int length = message.Length >= 16 ? (int)Marshal.ReadInt64(control) : 0;
            int level = message.Length >= 16 ? Marshal.ReadInt32(control, 8) : 0;
            int kind = message.Length >= 16 ? Marshal.ReadInt32(control, 12) : 0;
            if (level == 1 && kind == 1) // SCM_RIGHTS
            {
                for (int pos = 16; pos + 4 <= Math.Min(length, (int)message.Length); pos += 4)
                    new Microsoft.Win32.SafeHandles.SafeFileHandle(Marshal.ReadInt32(control, pos), true).Dispose();
            }
            if ((message.Flags & (8 | 32)) != 0 || count > remaining) throw new InvalidDataException("Truncated message."); // MSG_CTRUNC / MSG_TRUNC
            if (count == 0 && message.Length == 0) return 0;
            if (level != 1 || kind != 2 || length != 28 || message.Length is < 28 or > controlSize)
                throw new InvalidDataException("Unexpected regional ancillary data.");
            if (count == 0) return 0; // EOF can carry placeholder credentials
            byte[] credentials = new byte[12];
            Marshal.Copy(control + 16, credentials, 0, credentials.Length);
            if (!Matches(credentials)) throw new InvalidDataException("Regional peer changed.");
            Marshal.Copy(vector.Data, data, offset, (int)count);
            return (int)count;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    internal async Task<int> Read(Socket socket, byte[] data, int offset, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            int count = Receive(socket, data, offset);
            if (count >= 0) return count;
            await Task.Delay(5, ct);
        }
    }
}
