using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using CraftOS.Host;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class VerifiedWebArchiveTests
{
    private static readonly string Revision = new('a', 40);
    private static readonly string[] Required =
    [
        "index.html", "craftos.svg", "robots.txt", "calendar-callback.js",
        "calendar-google.html", "calendar-outlook.html",
        "licenses/dm-sans.txt", "licenses/lucide.txt", "licenses/ts-custom-error.txt",
        "licenses/zxing-browser.txt", "licenses/zxing-library.txt", "licenses/zxing-text-encoding.txt",
        "vorlagen/bmecat-12.xml", "vorlagen/datanorm-4.001", "vorlagen/datanorm-5.001",
        "assets/app.js", "assets/app.css", "assets/chunk.js"
    ];

    private const string Index = """
        <!doctype html>
        <html lang="de">
          <head>
            <meta charset="UTF-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1.0" />
            <meta name="description" content="CraftOS für Handwerksbetriebe. Persönlicher Zugang zu Kunden, Artikeln, Kalkulationen, Angeboten und Dokumenten." />
            <link rel="icon" href="/craftos.svg" type="image/svg+xml" />
            <title>CraftOS</title>
            <script type="module" crossorigin src="/assets/app.js"></script>
            <link rel="modulepreload" crossorigin href="/assets/chunk.js">
            <link rel="stylesheet" crossorigin href="/assets/app.css">
          </head>
          <body>
            <div id="root"></div>
          </body>
        </html>
        """;

    // Deliberately write the exact GNU USTAR field profile instead of relying
    // on TarWriter to silently normalize malformed fixtures.
    private static void PutOctal(byte[] header, int start, int count, long value)
    {
        string number = Convert.ToString(value, 8).PadLeft(count - 1, '0');
        Assert.Equal(count - 1, number.Length);
        Encoding.ASCII.GetBytes(number).CopyTo(header, start);
        header[start + count - 1] = 0;
    }

    private static void Checksum(byte[] header)
    {
        header.AsSpan(148, 8).Fill(32);
        long value = header.Sum(x => (long)x);
        PutOctal(header, 148, 7, value);
        header[155] = 32;
    }

    private static byte[] Header(string name, byte type, int size, string prefix = "")
    {
        var header = new byte[512];
        Encoding.ASCII.GetBytes(name).CopyTo(header, 0);
        PutOctal(header, 100, 8, type == (byte)'5' ? 493 : 420);
        PutOctal(header, 108, 8, 0);
        PutOctal(header, 116, 8, 0);
        PutOctal(header, 124, 12, size);
        PutOctal(header, 136, 12, 0);
        header[156] = type;
        Encoding.ASCII.GetBytes("ustar\0" + "00").CopyTo(header, 257);
        Encoding.ASCII.GetBytes(prefix).CopyTo(header, 345);
        Checksum(header);
        return header;
    }

    private static void Entry(Stream output, string name, byte type, byte[] bytes)
    {
        output.Write(Header(name, type, bytes.Length));
        output.Write(bytes);
        output.Write(new byte[(512 - bytes.Length % 512) % 512]);
    }

    private static byte[] Tar(Action<MemoryStream>? extra = null, byte[]? index = null, string? omit = null,
        int tail = 1024, bool terminate = true)
    {
        using var tar = new MemoryStream();
        foreach (var directory in new[] { "./", "./assets/", "./licenses/", "./vorlagen/" })
            Entry(tar, directory, (byte)'5', []);
        foreach (var name in Required)
            if (name != omit) Entry(tar, "./" + name, (byte)'0', name == "index.html"
                ? index ?? Encoding.UTF8.GetBytes(Index) : Encoding.UTF8.GetBytes(name));
        extra?.Invoke(tar);
        if (terminate) tar.Write(new byte[1024]);
        tar.Write(new byte[tail]);
        return tar.ToArray();
    }

    private static byte[] Gzip(byte[] tar)
    {
        using var output = new MemoryStream();
        output.Write(new byte[] { 31, 139, 8, 0, 0, 0, 0, 0, 0, 3 });
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
            deflate.Write(tar);
        uint crc = uint.MaxValue;
        foreach (byte value in tar)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? 0xedb88320u ^ (crc >> 1) : crc >> 1;
        }
        Span<byte> trailer = stackalloc byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(trailer[..4], ~crc);
        BinaryPrimitives.WriteUInt32LittleEndian(trailer[4..], (uint)tar.Length);
        output.Write(trailer);
        return output.ToArray();
    }

    internal static byte[] BoundedStressArchive()
    {
        // Used only by the separately opted-in QA Fact. Bounded and synthetic.
        var payload = new byte[8 * 1024 * 1024];
        new Random(411).NextBytes(payload);
        return Gzip(Tar(stream => Entry(stream, "./assets/stress.js", (byte)'0', payload)));
    }

    private static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static StaticWebCandidate Load(byte[] bytes) => VerifiedWebArchive.Load(bytes, Revision, bytes.Length, Digest(bytes));

    private static void Reject(byte[] archive)
    {
        var error = Assert.Throws<InvalidDataException>(() => Load(archive));
        Assert.Equal("Invalid verified Web archive.", error.Message);
        Assert.Null(error.InnerException);
    }

    private static DefaultHttpContext Request(string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Method = "GET";
        context.Request.Path = path;
        context.Features.Get<IHttpRequestFeature>()!.RawTarget = path;
        context.Response.Body = new MemoryStream();
        return context;
    }

    [Fact]
    public async Task VerifiedSnapshotServesExactOwnedBytesAndKeepsStrictResponder()
    {
        var source = Gzip(Tar());
        var candidate = Load(source);
        Array.Clear(source);
        var page = Request("/");
        Assert.True(await candidate.TryRespondAsync(page));
        Assert.Equal(Index, Encoding.UTF8.GetString(((MemoryStream)page.Response.Body).ToArray()));
        Assert.Contains("form-action 'self'", page.Response.Headers["Content-Security-Policy"].ToString());
        var asset = Request("/assets/app.js");
        Assert.True(await candidate.TryRespondAsync(asset));
        Assert.Equal("assets/app.js", Encoding.UTF8.GetString(((MemoryStream)asset.Response.Body).ToArray()));
        var calendar = Request("/calendar-google.html");
        Assert.False(await candidate.TryRespondAsync(calendar));
        Assert.False(await candidate.TryRespondAsync(Request("/api/v1/system/info")));
    }

    [Fact]
    public void ExpectedRevisionLengthAndDigestAreMandatory()
    {
        var source = Gzip(Tar());
        var digest = Digest(source);
        Assert.Throws<InvalidDataException>(() => VerifiedWebArchive.Load(source, "bad", source.Length, digest));
        Assert.Throws<InvalidDataException>(() => VerifiedWebArchive.Load(source, Revision, source.Length + 1, digest));
        Assert.Throws<InvalidDataException>(() => VerifiedWebArchive.Load(source, Revision, 128L * 1024 * 1024 + 1, digest));
        Assert.Throws<InvalidDataException>(() => VerifiedWebArchive.Load(source, Revision, source.Length, new string('0', 64)));
        Assert.Throws<InvalidDataException>(() => VerifiedWebArchive.Load(source, Revision, source.Length, digest.ToUpperInvariant()));
        source[20] ^= 1;
        Assert.Throws<InvalidDataException>(() => VerifiedWebArchive.Load(source, Revision, source.Length, digest));
    }

    [Fact]
    public void MalformedTruncatedOrConcatenatedGzipFailsEvenWithMatchingDigest()
    {
        var source = Gzip(Tar());
        var badHeader = source.ToArray();
        badHeader[3] = 8; // optional filename
        Reject(badHeader);
        var badCrc = source.ToArray();
        badCrc[^8] ^= 1;
        Reject(badCrc);
        var badSize = source.ToArray();
        badSize[^4] ^= 1;
        Reject(badSize);
        Reject(source[..^1]);
        // Keep the correct trailer while removing the end of the deflate
        // payload: truncation must never become successful EOF.
        Reject(source[..^9].Concat(source[^8..]).ToArray());
        Reject(source.Concat(new byte[] { 0 }).ToArray());
        Reject(source.Concat(Gzip([])).ToArray());
        Reject(source.Concat(Gzip(Tar())).ToArray());
        // Valid raw deflate + surplus payload bytes + original trailer.
        Reject(source[..^8].Concat(new byte[] { 0, 0 }).Concat(source[^8..]).ToArray());
    }

    [Theory]
    [InlineData("./assets/app.js", "0")]
    [InlineData("./assets/APP.js", "0")]
    [InlineData("./assets/", "5")]
    [InlineData("./assets/a/../escape", "0")]
    [InlineData("./assets//escape", "0")]
    [InlineData("./assets/no\\name", "0")]
    [InlineData("./assets/.hidden", "0")]
    [InlineData("./assets/encoded%2f.js", "0")]
    [InlineData("./assets/no-parent/file.js", "0")]
    [InlineData("/assets/escape.js", "0")]
    [InlineData("../escape", "0")]
    [InlineData("./secret.txt", "0")]
    [InlineData("./assets/unknown.map", "0")]
    [InlineData("./assets/link.js", "1")]
    [InlineData("./assets/link.js", "2")]
    [InlineData("./assets/device.js", "3")]
    [InlineData("./assets/pipe.js", "6")]
    [InlineData("./assets/pax.js", "x")]
    [InlineData("./assets/sparse.js", "S")]
    public void NoncanonicalMembersAndUnsupportedTypesAreRejected(string name, string kind)
    {
        Reject(Gzip(Tar(stream => Entry(stream, name, (byte)kind[0], kind == "5" ? [] : [1]))));
    }

    [Fact]
    public void TarChecksumMetadataPaddingAndBoundsFailClosed()
    {
        var valid = Tar();
        var badChecksum = valid.ToArray();
        badChecksum[0] ^= 1;
        Reject(Gzip(badChecksum));
        foreach (int field in new[] { 108, 116, 265, 297, 329, 337, 500 })
        {
            var header = Header("./assets/extra.js", (byte)'0', 1);
            header[field] = (byte)'1';
            Checksum(header);
            Reject(Gzip(Tar(stream => { stream.Write(header); stream.Write(new byte[512]); })));
        }
        var mode = Header("./assets/extra.js", (byte)'0', 1);
        PutOctal(mode, 100, 8, 4095); // set-id/special mode
        Checksum(mode);
        Reject(Gzip(Tar(stream => { stream.Write(mode); stream.Write(new byte[512]); })));

        var oversized = Header("./assets/big.js", (byte)'0', 64 * 1024 * 1024 + 1);
        Reject(Gzip(Tar(stream => stream.Write(oversized))));
        Reject(Gzip(Tar(stream =>
        {
            stream.Write(Header("./assets/padded.js", (byte)'0', 1));
            var block = new byte[512];
            block[511] = 1;
            stream.Write(block);
        })));
        Reject(Gzip(Tar(tail: 0, terminate: false)));
        Reject(Gzip(Tar(tail: 10241)));
        Reject(Gzip(Tar().Concat(new byte[] { 1 }).ToArray()));
        Reject(Gzip(Tar().Concat(Tar()).ToArray()));
        Reject(Gzip(Tar(stream =>
        {
            for (int i = 0; i < 4097; i++)
                Entry(stream, $"./assets/dir{i}/", (byte)'5', []);
        })));
    }

    [Fact]
    public void LongCanonicalUstarPrefixIsSupportedWithoutAlias()
    {
        string a = new('a', 90);
        string b = new('b', 40);
        var candidate = Load(Gzip(Tar(stream =>
        {
            Entry(stream, $"./assets/{a}/", (byte)'5', []);
            stream.Write(Header(b + "/", (byte)'5', 0, "./assets/" + a));
            stream.Write(Header("extra.js", (byte)'0', 1, "./assets/" + a + "/" + b));
            var block = new byte[512];
            block[0] = 1;
            stream.Write(block);
        })));
        Assert.NotNull(candidate);

        // A short name must not have a second prefix spelling.
        Reject(Gzip(Tar(stream =>
        {
            stream.Write(Header("app.js", (byte)'0', 1, "./assets"));
            stream.Write(new byte[512]);
        })));
    }

    [Theory]
    [InlineData("/assets/app.js", "/assets/missing.js")]
    [InlineData("/assets/app.css", "https://example.invalid/x.css")]
    [InlineData("type=\"module\"", "type=\"module\" type=\"module\"")]
    [InlineData("<div id=\"root\"></div>", "<div id=\"other\"></div>")]
    [InlineData("<title>CraftOS</title>", "<title>CraftOS</title>\n<script>alert(1)</script>")]
    public void IndexMustMatchNarrowTemplateAndRealContainedEntrypoints(string oldValue, string newValue)
    {
        Reject(Gzip(Tar(index: Encoding.UTF8.GetBytes(Index.Replace(oldValue, newValue, StringComparison.Ordinal)))));
    }

    [Fact]
    public void InvalidUtf8MissingPublicFileAndOversizeIndexFailClosed()
    {
        Reject(Gzip(Tar(index: [0xff])));
        Reject(Gzip(Tar(omit: "licenses/lucide.txt")));
        Reject(Gzip(Tar(index: new byte[128 * 1024 + 1])));
    }
}
