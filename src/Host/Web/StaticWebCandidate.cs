using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using System.Text.RegularExpressions;

namespace CraftOS.Host;

/// <summary>
/// Unregistered static candidate responder. Only a trusted, independently verified
/// public archive snapshot may be supplied. It neither reads paths nor authenticates
/// an archive. The future installer must establish that provenance and reject links,
/// special files and changing input before construction. Never pass a data directory.
/// </summary>
internal sealed class StaticWebCandidate
{
    private const int MaxFile = 64 * 1024 * 1024;
    private const int MaxIndex = 128 * 1024;
    private const long MaxTotal = 256L * 1024 * 1024;
    private const int MaxMembers = 4096;
    private static readonly Regex Segment = new("^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    // Keep aligned with the build-side public archive validator. Test calendar
    // fixtures may be present in a candidate but must not be served in production.
    private static readonly string[] Required =
    [
        "index.html", "craftos.svg", "robots.txt", "calendar-callback.js",
        "calendar-google.html", "calendar-outlook.html",
        "licenses/dm-sans.txt", "licenses/lucide.txt", "licenses/ts-custom-error.txt",
        "licenses/zxing-browser.txt", "licenses/zxing-library.txt", "licenses/zxing-text-encoding.txt",
        "vorlagen/bmecat-12.xml", "vorlagen/datanorm-4.001", "vorlagen/datanorm-5.001"
    ];
    private readonly Dictionary<string, Entry> files = new(StringComparer.Ordinal);

    internal StaticWebCandidate(IEnumerable<KeyValuePair<string, ReadOnlyMemory<byte>>> verifiedPublicFiles)
    {
        long total = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, contents) in verifiedPublicFiles)
        {
            if (seen.Count >= MaxMembers || !CanonicalName(name) || !seen.Add(name)
                || (!Required.Contains(name, StringComparer.Ordinal) && !name.StartsWith("assets/", StringComparison.Ordinal))
                || contents.Length > MaxFile || (total += contents.Length) > MaxTotal
                || (Required.Contains(name, StringComparer.Ordinal) && contents.IsEmpty)
                || (name == "index.html" && contents.Length > MaxIndex))
                throw new InvalidOperationException("Invalid verified Web candidate layout.");
            if (name is "calendar-google.html" or "calendar-outlook.html" or "calendar-callback.js")
                continue;
            var media = ContentType(name) ?? throw new InvalidOperationException("Unsupported Web candidate media.");
            // Copy at the trusted boundary, never hold writable caller memory. No
            // request-derived path or file handle is opened, even after construction.
            files.Add(name, new Entry(contents.ToArray(), media));
        }
        if (!Required.All(seen.Contains) || !files.Keys.Any(x => x.StartsWith("assets/", StringComparison.Ordinal)
                && x.EndsWith(".js", StringComparison.Ordinal) && files[x].Bytes.Length > 0)
            || !files.Keys.Any(x => x.StartsWith("assets/", StringComparison.Ordinal)
                && x.EndsWith(".css", StringComparison.Ordinal) && files[x].Bytes.Length > 0))
            throw new InvalidOperationException("Incomplete verified Web candidate.");
    }

    private static bool CanonicalName(string name) =>
        name.Length is > 0 and <= 256 && name.Split('/').All(x => Segment.IsMatch(x) && x is not "." and not "..");

    private static string? ContentType(string name) => Path.GetExtension(name) switch
    {
        ".html" when name == "index.html" => "text/html; charset=utf-8",
        ".js" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".txt" => "text/plain; charset=utf-8",
        ".woff2" => "font/woff2",
        ".woff" => "font/woff",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".ico" => "image/x-icon",
        ".xml" or ".001" when name.StartsWith("vorlagen/", StringComparison.Ordinal) => "application/octet-stream",
        _ => null
    };

    // False means not handled: existing routes/authorization remain authoritative.
    // Raw target equality rejects alternate encodings and normalized dot segments.
    internal async Task<bool> TryRespondAsync(HttpContext context)
    {
        var request = context.Request;
        if (!request.IsHttps || request.PathBase.HasValue || context.GetEndpoint() is not null
            || (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)))
            return false;
        var raw = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
        if (string.IsNullOrEmpty(raw)) return false;
        var query = raw.IndexOf('?');
        var path = query < 0 ? raw : raw[..query];
        if (!string.Equals(path, request.Path.Value, StringComparison.Ordinal)) return false;
        string name;
        if (path is "/" or "/mandanten" or "/ids/rueckgabe")
            name = "index.html";
        else if (path.StartsWith('/') && CanonicalName(path[1..]) && path != "/index.html")
            name = path[1..];
        else
            return false;
        if (!files.TryGetValue(name, out var entry)) return false;

        var response = context.Response;
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = entry.Media;
        response.ContentLength = entry.Bytes.Length;
        response.Headers.CacheControl = "no-store";
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers["Referrer-Policy"] = "no-referrer";
        // Conservative candidate policy; must pass real browser acceptance before
        // registration. Do not silently relax to allow arbitrary script or origins.
        response.Headers["Content-Security-Policy"] =
            "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; base-uri 'none'; object-src 'none'; frame-ancestors 'none'; form-action 'self'";
        if (name.StartsWith("vorlagen/", StringComparison.Ordinal))
            response.Headers.ContentDisposition = "attachment";
        if (!HttpMethods.IsHead(request.Method))
            await response.Body.WriteAsync(entry.Bytes.AsMemory(), context.RequestAborted);
        return true;
    }

    private sealed record Entry(byte[] Bytes, string Media);
}
