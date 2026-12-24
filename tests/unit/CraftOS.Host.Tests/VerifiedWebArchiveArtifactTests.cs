using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CraftOS.Host;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Xunit;

namespace CraftOS.Host.Tests;

// Opt-in only. A dedicated isolated QA run must filter these exact two Facts
// and prove both Pass in its actual xUnit report, not only a zero exit status.
public sealed class VerifiedWebArchiveArtifactTests(ITestOutputHelper output)
{
    private const int MaxCompressed = 128 * 1024 * 1024;
    private static readonly Regex Revision = new(@"\A[a-f0-9]{40}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Digest = new(@"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Asset = new("(?:src|href)=\"(/assets/[A-Za-z0-9._/-]+)\"",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    public static bool Enabled => Environment.GetEnvironmentVariable("CRAFTOS_QA_WEB_ARCHIVE") == "1";

    [Fact(Skip = "Isolated actual Web artifact QA must be explicitly enabled.", SkipUnless = nameof(Enabled))]
    public async Task OriginalViteArchiveLoadsAndServesVerifiedEntrypoints()
    {
        var (bytes, revision, length, digest) = Original();
        var candidate = Observe(bytes, revision, length, digest, "original");

        var page = Request("/");
        Assert.True(await candidate.TryRespondAsync(page), "Verified index route not handled.");
        Assert.Equal("text/html; charset=utf-8", page.Response.ContentType);
        Assert.Equal("no-store", page.Response.Headers.CacheControl.ToString());
        string csp = page.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("form-action 'self'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        var index = Encoding.UTF8.GetString(((MemoryStream)page.Response.Body).ToArray());
        var paths = Asset.Matches(index).Select(x => x.Groups[1].Value).ToArray();
        Assert.True(paths.Any(x => x.EndsWith(".js", StringComparison.Ordinal)) &&
            paths.Any(x => x.EndsWith(".css", StringComparison.Ordinal)), "Missing verified entrypoints.");
        Assert.Equal(paths.Length, paths.Distinct(StringComparer.Ordinal).Count());

        foreach (string path in paths)
        {
            var get = Request(path);
            Assert.True(await candidate.TryRespondAsync(get), "Verified entrypoint not served.");
            Assert.True(get.Response.Body.Length > 0, "Empty verified entrypoint.");
            Assert.Equal((long?)get.Response.Body.Length, get.Response.ContentLength);
            Assert.Equal(path.EndsWith(".js", StringComparison.Ordinal)
                ? "text/javascript; charset=utf-8" : "text/css; charset=utf-8", get.Response.ContentType);
            var head = Request(path, "HEAD");
            Assert.True(await candidate.TryRespondAsync(head), "Verified HEAD not served.");
            Assert.Equal(get.Response.ContentLength, head.Response.ContentLength);
            Assert.Equal(0L, head.Response.Body.Length);
        }

        Assert.False(await candidate.TryRespondAsync(Request("/calendar-google.html")));
        Assert.False(await candidate.TryRespondAsync(Request("/calendar-outlook.html")));
        Assert.False(await candidate.TryRespondAsync(Request("/calendar-callback.js")));
        Assert.False(await candidate.TryRespondAsync(Request("/api/v1/system/info")));
        Assert.False(await candidate.TryRespondAsync(Request("/health/ready")));
    }

    [Fact(Skip = "Isolated bounded Web loader stress must be explicitly enabled.", SkipUnless = nameof(Enabled))]
    public async Task BoundedEightMiBIncompressibleFixtureStillLoads()
    {
        // No real customer content and no browser execution. Random(seed) is
        // deterministic, with a deliberately modest 8 MiB data bound.
        var bytes = VerifiedWebArchiveTests.BoundedStressArchive();
        Assert.InRange(bytes.Length, 8 * 1024 * 1024, 9 * 1024 * 1024);
        var candidate = Observe(bytes, new string('b', 40), bytes.Length,
            Convert.ToHexStringLower(SHA256.HashData(bytes)), "synthetic8MiB");
        var head = Request("/assets/stress.js", "HEAD");
        Assert.True(await candidate.TryRespondAsync(head));
        Assert.Equal(8L * 1024 * 1024, head.Response.ContentLength);
        Assert.Equal(0L, head.Response.Body.Length);
    }

    private StaticWebCandidate Observe(byte[] bytes, string revision, long length, string digest, string label)
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var cpuBefore = process.TotalProcessorTime;
        var elapsed = Stopwatch.StartNew();
        var candidate = VerifiedWebArchive.Load(bytes, revision, length, digest);
        elapsed.Stop();
        process.Refresh();
        var cpu = process.TotalProcessorTime - cpuBefore;
        // Process-wide high-water RSS (not attributable solely to this method).
        // Fixed label and numbers only; no paths, digests, environments or data.
        output.WriteLine(FormattableString.Invariant(
            $"WEB_QA {label} compressed_bytes={bytes.Length} wall_ms={elapsed.ElapsedMilliseconds} cpu_ms={(long)cpu.TotalMilliseconds} process_peak_rss_bytes={process.PeakWorkingSet64}"));
        return candidate;
    }

    private static (byte[] Bytes, string Revision, long Length, string Digest) Original()
    {
        if (!OperatingSystem.IsLinux()) throw Missing();
        var revision = Environment.GetEnvironmentVariable("CRAFTOS_QA_WEB_REVISION");
        var sha = Environment.GetEnvironmentVariable("CRAFTOS_QA_WEB_SHA256");
        var lengthText = Environment.GetEnvironmentVariable("CRAFTOS_QA_WEB_LENGTH");
        var runnerTemp = Environment.GetEnvironmentVariable("RUNNER_TEMP");
        if (revision is null || !Revision.IsMatch(revision) ||
            revision != Environment.GetEnvironmentVariable("GITHUB_SHA") ||
            sha is null || !Digest.IsMatch(sha) ||
            !long.TryParse(lengthText, NumberStyles.None, CultureInfo.InvariantCulture, out long length) ||
            length is < 20 or > MaxCompressed ||
            runnerTemp is null || !Path.IsPathFullyQualified(runnerTemp))
            throw Missing();

        // The workflow must create this fixed, private staged directory itself
        // and independently pin size/hash from the original build before copying.
        // No general path input or production loader/filesystem contract here.
        try
        {
            var root = Path.Combine(runnerTemp, "craftos-installer-web-qa");
            var directory = Path.Combine(root, "staged");
            var privateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            foreach (string folder in new[] { root, directory })
            {
                var info = new DirectoryInfo(folder);
                if (!info.Exists || info.LinkTarget is not null || File.GetUnixFileMode(folder) != privateMode)
                    throw Missing();
            }
            var path = Path.Combine(directory, "craftos-web-" + revision + ".tar.gz");
            var file = new FileInfo(path);
            if (!file.Exists || file.LinkTarget is not null || file.Length != length ||
                File.GetUnixFileMode(path) != (UnixFileMode.UserRead | UnixFileMode.UserWrite))
                throw Missing();

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != length) throw Missing();
            var bytes = new byte[checked((int)length)];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw Missing();
            return (bytes, revision, length, sha);
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
        {
            // Fixed diagnostic rather than paths or arbitrary OS exception text.
            throw Missing();
        }
    }

    private static InvalidOperationException Missing() => new("Required isolated Web artifact QA input is missing or invalid.");

    private static DefaultHttpContext Request(string path, string method = "GET")
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Method = method;
        context.Request.Path = path;
        context.Features.Get<IHttpRequestFeature>()!.RawTarget = path;
        context.Response.Body = new MemoryStream();
        return context;
    }
}
