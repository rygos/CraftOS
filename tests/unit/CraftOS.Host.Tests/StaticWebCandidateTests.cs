using CraftOS.Host;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class StaticWebCandidateTests
{
    private static Dictionary<string, ReadOnlyMemory<byte>> Fixture()
    {
        string[] names = [
            "index.html", "craftos.svg", "robots.txt", "calendar-callback.js",
            "calendar-google.html", "calendar-outlook.html",
            "licenses/dm-sans.txt", "licenses/lucide.txt", "licenses/ts-custom-error.txt",
            "licenses/zxing-browser.txt", "licenses/zxing-library.txt", "licenses/zxing-text-encoding.txt",
            "vorlagen/bmecat-12.xml", "vorlagen/datanorm-4.001", "vorlagen/datanorm-5.001",
            "assets/main-ab1.js", "assets/main-ab1.css", "assets/dm-sans.woff2"
        ];
        return names.ToDictionary(x => x, x => (ReadOnlyMemory<byte>)System.Text.Encoding.UTF8.GetBytes(x));
    }

    private static DefaultHttpContext Request(string path, string? target = null, string method = "GET")
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Method = method;
        context.Request.Path = path;
        context.Features.Get<IHttpRequestFeature>()!.RawTarget = target ?? path;
        context.Response.Body = new MemoryStream();
        return context;
    }

    [Theory]
    [InlineData("/", "index.html", "text/html; charset=utf-8")]
    [InlineData("/mandanten", "index.html", "text/html; charset=utf-8")]
    [InlineData("/ids/rueckgabe", "index.html", "text/html; charset=utf-8")]
    [InlineData("/assets/main-ab1.js", "assets/main-ab1.js", "text/javascript; charset=utf-8")]
    [InlineData("/assets/main-ab1.css", "assets/main-ab1.css", "text/css; charset=utf-8")]
    [InlineData("/assets/dm-sans.woff2", "assets/dm-sans.woff2", "font/woff2")]
    [InlineData("/vorlagen/bmecat-12.xml", "vorlagen/bmecat-12.xml", "application/octet-stream")]
    public async Task KnownRoutesAndAssetsUseFixedTypes(string path, string name, string media)
    {
        var candidate = new StaticWebCandidate(Fixture());
        var context = Request(path, path + "?synthetic=1");
        Assert.True(await candidate.TryRespondAsync(context));
        Assert.Equal(200, context.Response.StatusCode);
        Assert.Equal(media, context.Response.ContentType);
        Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
        Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"].ToString());
        Assert.Equal("no-referrer", context.Response.Headers["Referrer-Policy"].ToString());
        Assert.Contains("frame-ancestors 'none'", context.Response.Headers["Content-Security-Policy"].ToString());
        Assert.Equal(name, System.Text.Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray()));
        Assert.Equal((long)name.Length, context.Response.ContentLength);
        if (path.StartsWith("/vorlagen/", StringComparison.Ordinal))
            Assert.Equal("attachment", context.Response.Headers.ContentDisposition.ToString());
    }

    [Theory]
    [InlineData("/api/v1/system/info", null, "GET")]
    [InlineData("/api/v1/sign-in", null, "GET")]
    [InlineData("/health/ready", null, "GET")]
    [InlineData("/assets/missing.js", null, "GET")]
    [InlineData("/assets/main-ab1.js", "/assets/../assets/main-ab1.js", "GET")]
    [InlineData("/assets/main-ab1.js", "/assets/%6dain-ab1.js", "GET")]
    [InlineData("/assets/main-ab1.js", "/assets//main-ab1.js", "GET")]
    [InlineData("/assets/main-ab1.js", "https://example.test/assets/main-ab1.js", "GET")]
    [InlineData("/ASSETS/main-ab1.js", null, "GET")]
    [InlineData("/index.html", null, "GET")]
    [InlineData("/calendar-google.html", null, "GET")]
    [InlineData("/calendar-outlook.html", null, "GET")]
    [InlineData("/calendar-callback.js", null, "GET")]
    [InlineData("/unknown", null, "GET")]
    [InlineData("/", null, "POST")]
    [InlineData("/assets/main-ab1.js", null, "OPTIONS")]
    public async Task UnknownNoncanonicalAndNonreadRequestsAreNotHandled(string path, string? target, string method)
    {
        var context = Request(path, target, method);
        Assert.False(await new StaticWebCandidate(Fixture()).TryRespondAsync(context));
        Assert.Empty(context.Response.Headers);
        Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public async Task HttpsAndRegisteredEndpointsRemainAuthoritative()
    {
        var candidate = new StaticWebCandidate(Fixture());
        var context = Request("/");
        context.Request.Scheme = "http";
        Assert.False(await candidate.TryRespondAsync(context));
        context.Request.Scheme = "https";
        context.Request.PathBase = "/other";
        Assert.False(await candidate.TryRespondAsync(context));
        context.Request.PathBase = PathString.Empty;
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, EndpointMetadataCollection.Empty, "existing"));
        Assert.False(await candidate.TryRespondAsync(context));
    }

    [Fact]
    public async Task HeadHasIdenticalHeadersAndNoBodyAndSnapshotDoesNotAliasCaller()
    {
        var fixture = Fixture();
        byte[] source = [1, 2, 3];
        fixture["assets/main-ab1.js"] = source;
        var candidate = new StaticWebCandidate(fixture);
        source[0] = 9;
        fixture.Clear();
        var head = Request("/assets/main-ab1.js", method: "HEAD");
        var get = Request("/assets/main-ab1.js");
        Assert.True(await candidate.TryRespondAsync(head));
        Assert.True(await candidate.TryRespondAsync(get));
        Assert.Equal(get.Response.ContentLength, head.Response.ContentLength);
        Assert.Equal(get.Response.ContentType, head.Response.ContentType);
        Assert.Equal(0, head.Response.Body.Length);
        Assert.Equal(new byte[] { 1, 2, 3 }, ((MemoryStream)get.Response.Body).ToArray());
    }

    [Theory]
    [InlineData("secret.txt")]
    [InlineData("assets/../secret.js")]
    [InlineData("assets/hidden.html")]
    [InlineData("assets/raw.map")]
    [InlineData("assets/encoded%2f.js")]
    public void UnexpectedSnapshotMembersFailClosed(string name)
    {
        var fixture = Fixture();
        fixture[name] = new byte[] { 1 };
        Assert.Throws<InvalidOperationException>(() => new StaticWebCandidate(fixture));
    }

    [Fact]
    public void MissingDuplicateEmptyAndOversizedIndexFailClosed()
    {
        var fixture = Fixture();
        Assert.Throws<InvalidOperationException>(() => new StaticWebCandidate(fixture.Concat(fixture)));
        fixture["index.html"] = new byte[128 * 1024 + 1];
        Assert.Throws<InvalidOperationException>(() => new StaticWebCandidate(fixture));
        fixture["index.html"] = ReadOnlyMemory<byte>.Empty;
        Assert.Throws<InvalidOperationException>(() => new StaticWebCandidate(fixture));
        fixture.Remove("index.html");
        Assert.Throws<InvalidOperationException>(() => new StaticWebCandidate(fixture));
    }
}
