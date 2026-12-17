using System.Text.Json.Serialization;
using CraftOS.Identity.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public sealed class IdentityReturn;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExternalStart(string? Provider);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExternalFinish(string? Device, string? Code);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class DirectoryInput
{
    public string? Provider { get; init; }
    public string? Login { get; init; }
    public string? Password { get; init; }
    public string? Device { get; init; }
    public string? Code { get; init; }
}

public static class ExternalEndpoints
{
    private const string Correlation = "__Host-craftos-correlation";
    private const string Ticket = "__Host-craftos-pending";
    private static CookieOptions Temporary(bool callback) => new()
    {
        Path = "/", Secure = true, HttpOnly = true, IsEssential = true,
        SameSite = callback ? SameSiteMode.None : SameSiteMode.Strict, MaxAge = TimeSpan.FromMinutes(callback ? 5 : 2)
    };

    public static void MapExternalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var signIn = endpoints.MapGroup("/api/v1/auth").WithTags("Identity").WithMetadata(new PublicSignIn());
        signIn.MapGet("/providers", (IExternalSignIn service) => service.List());
        signIn.MapPost("/directory", (DirectoryInput input, IExternalSignIn service, CancellationToken ct) =>
            service.Directory(input.Provider, input.Login, input.Password, input.Device, input.Code, ct))
            .RequireRateLimiting("directory");
        var sso = signIn.MapGroup("/sso");
        sso.MapPost("/start", (ExternalStart input, HttpContext context, IExternalSignIn service) =>
        {
            var redirect = service.Start(input.Provider, context.Request.Headers.Origin.ToString());
            context.Response.Cookies.Delete(Ticket, Temporary(false));
            context.Response.Cookies.Append(Correlation, redirect.Correlation, Temporary(true));
            return TypedResults.Ok(new { redirect.Url });
        }).RequireRateLimiting("external");
        sso.MapPost("/return/{id}", Confirm).WithMetadata(new IdentityReturn()).RequireRateLimiting("external-return");
        sso.MapPost("/finish", async (ExternalFinish input, HttpContext context, IExternalSignIn service, CancellationToken ct) =>
        {
            var result = await service.Finish(context.Request.Cookies[Ticket], context.Request.Headers.Origin.ToString(),
                input.Device, input.Code, ct);
            context.Response.Cookies.Delete(Ticket, Temporary(false));
            return result;
        }).RequireRateLimiting("external-finish");
        sso.MapPost("/cancel", (HttpContext context) =>
        {
            context.Response.Cookies.Delete(Correlation, Temporary(true));
            context.Response.Cookies.Delete(Ticket, Temporary(false));
            return TypedResults.NoContent();
        }).RequireRateLimiting("external");
    }

    private static async Task<IResult> Confirm(string id, HttpContext context, IExternalSignIn service, CancellationToken ct)
    {
        var request = context.Request;
        if (!request.HasFormContentType || request.ContentType?.Split(';')[0].Trim() != "application/x-www-form-urlencoded"
            || request.ContentLength is not (> 0 and <= 200000)) return TypedResults.BadRequest();
        IFormCollection form;
        try { form = await request.ReadFormAsync(ct); }
        catch (InvalidDataException) { return TypedResults.BadRequest(); }
        if (form.Any(pair => pair.Value.Count != 1) || form.ContainsKey("error")) return TypedResults.BadRequest();
        var saml = form.ContainsKey("SAMLResponse");
        if (saml == form.ContainsKey("code") || saml == form.ContainsKey("state")
            || saml != form.ContainsKey("RelayState")) return TypedResults.BadRequest();
        var state = form[saml ? "RelayState" : "state"].ToString();
        var value = form[saml ? "SAMLResponse" : "code"].ToString();
        var result = await service.Confirm(id, saml, request.Headers.Origin.ToString(), request.Cookies[Correlation],
            state, value, form["iss"].FirstOrDefault(), ct);
        context.Response.Cookies.Delete(Correlation, Temporary(true));
        context.Response.Cookies.Append(Ticket, result.Ticket, Temporary(false));
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        return TypedResults.Redirect(result.ReturnUrl);
    }
}
