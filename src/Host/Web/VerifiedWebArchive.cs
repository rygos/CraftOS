using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CraftOS.Host;

/// <summary>
/// Unregistered candidate-only loader. The caller must obtain the revision,
/// compressed length and digest independently (not from the archive itself),
/// authenticate that expectation and supply a private, stable snapshot. This
/// class verifies integrity, not release authenticity or deployment approval.
/// It has no filesystem or request access.
/// </summary>
internal static class VerifiedWebArchive
{
    private const int MaxCompressed = 128 * 1024 * 1024;
    private const int MaxExpanded = 256 * 1024 * 1024;
    private const int MaxFile = 64 * 1024 * 1024;
    private const int MaxIndex = 128 * 1024;
    private const int MaxMembers = 4096;
    private const int Block = 512;
    private const int MaxTail = 10240;
    private static readonly Regex Revision = new(@"\A[a-f0-9]{40}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Digest = new(@"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Segment = new(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,99}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    // Narrow line-oriented Vite output profile, not a general HTML sanitizer
    // or parser. The actual original index template is part of this contract.
    // New markup or build output requires reviewed changes and real-bundle QA.
    private static readonly string[] IndexHead =
    [
        "<!doctype html>", "<html lang=\"de\">", "<head>",
        "<meta charset=\"UTF-8\" />",
        "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\" />",
        "<meta name=\"description\" content=\"CraftOS für Handwerksbetriebe. Persönlicher Zugang zu Kunden, Artikeln, Kalkulationen, Angeboten und Dokumenten.\" />",
        "<link rel=\"icon\" href=\"/craftos.svg\" type=\"image/svg+xml\" />",
        "<title>CraftOS</title>"
    ];
    private static readonly string[] IndexTail = ["</head>", "<body>", "<div id=\"root\"></div>", "</body>", "</html>"];
    private const string ScriptPrefix = "<script type=\"module\" crossorigin src=\"";
    private const string StylePrefix = "<link rel=\"stylesheet\" crossorigin href=\"";
    private const string PreloadPrefix = "<link rel=\"modulepreload\" crossorigin href=\"";
    private const string ScriptSuffix = "\"></script>";
    private const string LinkSuffix = "\">";

    internal static StaticWebCandidate Load(ReadOnlyMemory<byte> compressedSnapshot,
        string expectedRevision, long expectedLength, string expectedSha256)
    {
        if (expectedRevision is null || expectedSha256 is null || !Revision.IsMatch(expectedRevision) || !Digest.IsMatch(expectedSha256) ||
            expectedLength is < 20 or > MaxCompressed || compressedSnapshot.Length != expectedLength)
            throw Invalid();

        // Authenticate the exact bytes that will be parsed: do not hash a path
        // and then reopen it. The caller's memory is never retained.
        var snapshot = compressedSnapshot.ToArray();
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(snapshot), Convert.FromHexString(expectedSha256)))
            throw Invalid();

        // GNU gzip -n (no optional fields, mtime zero, default compression,
        // Unix OS). Reject extra headers, concatenated streams and suffixes.
        if (!snapshot.AsSpan(0, 10).SequenceEqual(new byte[] { 31, 139, 8, 0, 0, 0, 0, 0, 0, 3 }))
            throw Invalid();

        try
        {
            using var input = new ExactDeflateInput(snapshot, 10, snapshot.Length - 18);
            using var deflate = new DeflateStream(input, CompressionMode.Decompress);
            var reader = new BoundedTarInput(deflate);
            var files = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var directories = new HashSet<string>(StringComparer.Ordinal);
            var header = new byte[Block];

            while (true)
            {
                reader.ReadExactly(header);
                if (Zero(header))
                {
                    reader.ReadExactly(header);
                    if (!Zero(header)) throw Invalid();
                    reader.ReadTail();
                    break;
                }

                if (seen.Count >= MaxMembers || !header.AsSpan(257, 6).SequenceEqual("ustar\0"u8) ||
                    header[263] != (byte)'0' || header[264] != (byte)'0' ||
                    (header[156] != (byte)'0' && header[156] != (byte)'5') || !Zero(header.AsSpan(157, 100)) ||
                    !Zero(header.AsSpan(265, 64)) || !Zero(header.AsSpan(500, 12)))
                    throw Invalid();

                // The build emits canonical USTAR octal fields and unsigned
                // checksum. No GNU/PAX/base-256 metadata, links or device entries.
                var expectedChecksum = Octal(header.AsSpan(148, 8), checksum: true);
                long checksum = 0;
                for (int i = 0; i < Block; i++) checksum += i is >= 148 and < 156 ? 32 : header[i];
                if (checksum != expectedChecksum || Octal(header.AsSpan(108, 8)) != 0 ||
                    Octal(header.AsSpan(116, 8)) != 0 || Octal(header.AsSpan(100, 8)) > 511)
                    throw Invalid();
                _ = Octal(header.AsSpan(136, 12)); // timestamp is metadata only
                // GNU tar leaves these unused fields zero-filled or ASCII octal zero.
                if (!UnusedNumber(header.AsSpan(329, 8)) || !UnusedNumber(header.AsSpan(337, 8)))
                    throw Invalid();

                long length = Octal(header.AsSpan(124, 12));
                if (length > MaxFile) throw Invalid();
                bool directory = header[156] == (byte)'5';
                var name = MemberName(header, directory);
                if ((name == "." && seen.Count != 0) || (name != "." && !directories.Contains(Parent(name))) ||
                    !seen.Add(name)) throw Invalid();

                if (directory)
                {
                    if (length != 0 || (name is not ("." or "assets" or "licenses" or "vorlagen")
                        && !name.StartsWith("assets/", StringComparison.Ordinal))) throw Invalid();
                    directories.Add(name);
                    continue;
                }

                if (name == "." || (name == "index.html" && (length is < 1 or > MaxIndex)))
                    throw Invalid();
                int padding = (Block - (int)length % Block) % Block;
                reader.RequireCapacity(length + padding);
                var content = new byte[(int)length];
                reader.ReadExactly(content);
                reader.ReadExactly(header.AsSpan(0, padding));
                if (!Zero(header.AsSpan(0, padding))) throw Invalid();
                files.Add(name, content);
            }

            // DeflateStream can otherwise silently stop at incomplete input or
            // read ahead across a member boundary. ExactDeflateInput deliberately
            // throws on nonempty reads beyond the payload and feeds one byte at a
            // time. A successful EOF must therefore be the inflater's own final
            // block and must consume the entire payload before the fixed trailer.
            if (input.Remaining != 0 ||
                BinaryPrimitives.ReadUInt32LittleEndian(snapshot.AsSpan(snapshot.Length - 8, 4)) != reader.Crc ||
                BinaryPrimitives.ReadUInt32LittleEndian(snapshot.AsSpan(snapshot.Length - 4, 4)) != reader.Expanded)
                throw Invalid();

            CheckIndex(files);
            return new StaticWebCandidate(files);
        }
        catch (Exception error) when (error is InvalidDataException || error is IOException || error is InvalidOperationException
            || error is ArgumentException || error is OverflowException)
        {
            // Fixed error only: no inner exception, paths, names, digest or content.
            throw Invalid();
        }
    }

    private static void CheckIndex(Dictionary<string, ReadOnlyMemory<byte>> files)
    {
        if (!files.TryGetValue("index.html", out var index)) throw Invalid();
        string text = StrictUtf8.GetString(index.Span);
        string[] lines = text.Split('\n').Select(x => x.TrimEnd('\r').Trim(' ', '\t'))
            .Where(x => x.Length != 0).ToArray();
        if (lines.Length <= IndexHead.Length + IndexTail.Length ||
            !lines.Take(IndexHead.Length).SequenceEqual(IndexHead, StringComparer.Ordinal) ||
            !lines.TakeLast(IndexTail.Length).SequenceEqual(IndexTail, StringComparer.Ordinal))
            throw Invalid();

        bool script = false, style = false;
        var referenced = new HashSet<string>(StringComparer.Ordinal);
        foreach (string line in lines.Skip(IndexHead.Length).Take(lines.Length - IndexHead.Length - IndexTail.Length))
        {
            string path;
            string suffix;
            if (line.StartsWith(ScriptPrefix, StringComparison.Ordinal) && line.EndsWith(ScriptSuffix, StringComparison.Ordinal))
            {
                if (script) throw Invalid();
                script = true;
                path = line[ScriptPrefix.Length..^ScriptSuffix.Length];
                suffix = ".js";
            }
            else if (line.StartsWith(StylePrefix, StringComparison.Ordinal) && line.EndsWith(LinkSuffix, StringComparison.Ordinal))
            {
                style = true;
                path = line[StylePrefix.Length..^LinkSuffix.Length];
                suffix = ".css";
            }
            else if (line.StartsWith(PreloadPrefix, StringComparison.Ordinal) && line.EndsWith(LinkSuffix, StringComparison.Ordinal))
            {
                path = line[PreloadPrefix.Length..^LinkSuffix.Length];
                suffix = ".js";
            }
            else throw Invalid();

            if (!path.StartsWith("/assets/", StringComparison.Ordinal) || !path.EndsWith(suffix, StringComparison.Ordinal) ||
                !Canonical(path[1..]) || !referenced.Add(path) || !files.TryGetValue(path[1..], out var bytes) || bytes.IsEmpty)
                throw Invalid();
        }
        if (!script || !style) throw Invalid();
    }

    private static string MemberName(byte[] header, bool directory)
    {
        var prefix = Text(header.AsSpan(345, 155));
        var raw = Text(header.AsSpan(0, 100));
        if (raw.Length == 0) throw Invalid();
        string full = prefix.Length == 0 ? raw : prefix + "/" + raw;
        if (prefix.Length != 0 && full.Length <= 100) throw Invalid();
        if (directory && full == "./") return ".";
        if (!full.StartsWith("./", StringComparison.Ordinal) ||
            directory != full.EndsWith("/", StringComparison.Ordinal)) throw Invalid();
        string name = directory ? full[2..^1] : full[2..];
        if (!Canonical(name)) throw Invalid();
        return name;
    }

    private static bool Canonical(string name) =>
        name.Length is > 0 and <= 256 && name.Split('/').All(x => Segment.IsMatch(x) && x is not "." and not "..");

    private static string Parent(string name)
    {
        int slash = name.LastIndexOf('/');
        return slash < 0 ? "." : name[..slash];
    }

    private static string Text(ReadOnlySpan<byte> field)
    {
        int end = field.IndexOf((byte)0);
        if (end < 0) end = field.Length;
        else if (!Zero(field[end..])) throw Invalid();
        for (int i = 0; i < end; i++) if (field[i] is < 32 or > 126) throw Invalid();
        return Encoding.ASCII.GetString(field[..end]);
    }

    private static long Octal(ReadOnlySpan<byte> field, bool checksum = false)
    {
        int digits = field.Length - (checksum ? 2 : 1);
        if (field[digits] != 0 || (checksum && field[^1] != 32)) throw Invalid();
        long value = 0;
        foreach (byte digit in field[..digits])
        {
            if (digit is < (byte)'0' or > (byte)'7') throw Invalid();
            value = checked(value * 8 + digit - (byte)'0');
        }
        return value;
    }

    private static bool UnusedNumber(ReadOnlySpan<byte> field) => Zero(field) || Octal(field) == 0;

    private static bool Zero(ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes) if (value != 0) return false;
        return true;
    }

    private static InvalidDataException Invalid() => new("Invalid verified Web archive.");

    // A nonseekable bounded DEFLATE payload. A read past the fixed endpoint
    // is an error, not EOF; DeflateStream.Read returns zero only when finished.
    // Single-byte reads avoid hiding unused compressed bytes in its buffer.
    private sealed class ExactDeflateInput(byte[] bytes, int start, int count) : Stream
    {
        private int consumed;
        internal int Remaining => count - consumed;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int length) => Read(buffer.AsSpan(offset, length));
        public override int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty) return 0;
            if (Remaining == 0) throw Invalid();
            buffer[0] = bytes[start + consumed++];
            return 1;
        }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int length) => throw new NotSupportedException();
    }

    private sealed class BoundedTarInput(Stream input)
    {
        private static readonly uint[] Table = MakeCrcTable();
        private uint crc = uint.MaxValue;
        internal uint Expanded { get; private set; }
        internal uint Crc => ~crc;

        internal void RequireCapacity(long length)
        {
            if (length < 0 || Expanded + length > MaxExpanded) throw Invalid();
        }

        private int Read(Span<byte> target)
        {
            int read = input.Read(target);
            RequireCapacity(read);
            foreach (byte value in target[..read]) crc = Table[(crc ^ value) & 255] ^ (crc >> 8);
            Expanded += (uint)read;
            return read;
        }

        internal void ReadExactly(Span<byte> target)
        {
            RequireCapacity(target.Length);
            while (!target.IsEmpty)
            {
                int read = Read(target);
                if (read == 0) throw Invalid();
                target = target[read..];
            }
        }

        internal void ReadTail()
        {
            Span<byte> block = stackalloc byte[Block];
            int tail = 0;
            while (true)
            {
                int first = Read(block[..1]);
                if (first == 0) return;
                if (tail >= MaxTail) throw Invalid();
                ReadExactly(block[1..]);
                if (!Zero(block)) throw Invalid();
                tail += Block;
            }
        }

        private static uint[] MakeCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < table.Length; i++)
            {
                uint value = i;
                for (int bit = 0; bit < 8; bit++)
                    value = (value & 1) != 0 ? 0xedb88320u ^ (value >> 1) : value >> 1;
                table[i] = value;
            }
            return table;
        }
    }
}
