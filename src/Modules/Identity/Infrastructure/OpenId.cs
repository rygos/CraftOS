using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CraftOS.Identity;

public sealed partial class ExternalSignIn
{
    private string OpenIdStart(Provider provider, Flow flow, string state) =>
        QueryHelpers.AddQueryString(provider.Endpoint!.AbsoluteUri, new Dictionary<string, string?>
        {
            ["client_id"] = provider.ClientId, ["redirect_uri"] = Callback(provider), ["scope"] = "openid",
            ["response_type"] = "code", ["response_mode"] = "form_post", ["state"] = state, ["nonce"] = flow.Nonce,
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(flow.Verifier))),
            ["code_challenge_method"] = "S256"
        });

    private async Task<string> OpenIdSubject(Provider provider, Flow flow, string code, CancellationToken ct)
    {
        if (code.Length > 4096 || code.Any(char.IsControl)) throw Rejected();
        using var client = clients.CreateClient("oidc");
        using var request = new HttpRequestMessage(HttpMethod.Post, provider.TokenEndpoint);
        var clientAuth = WebUtility.UrlEncode(provider.ClientId) + ":" + WebUtility.UrlEncode(provider.ClientSecret);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(clientAuth)));
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = Callback(provider),
            ["code_verifier"] = flow.Verifier
        });
        try
        {
            using var response = await client.SendAsync(request, ct);
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType?.MediaType != "application/json")
                throw Rejected();
            var jsonOptions = new JsonDocumentOptions { AllowDuplicateProperties = false };
            using var result = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct), jsonOptions);
            if (!result.RootElement.TryGetProperty("id_token", out var value) || value.GetString() is not { Length: > 0 } jwt)
                throw Rejected();
            using var certificate = provider.SigningCertificate();
            var verified = await new JsonWebTokenHandler().ValidateTokenAsync(jwt, new TokenValidationParameters
            {
                RequireSignedTokens = true, ValidateIssuerSigningKey = true, IssuerSigningKey = new X509SecurityKey(certificate),
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256], ValidateIssuer = true, ValidIssuer = provider.Issuer,
                ValidateAudience = true, RequireAudience = true, ValidAudience = provider.ClientId,
                IgnoreTrailingSlashWhenValidatingAudience = false, ValidateLifetime = true, RequireExpirationTime = true,
                ClockSkew = TimeSpan.FromSeconds(30), IncludeTokenOnFailedValidation = false
            });
            if (!verified.IsValid || verified.SecurityToken is not JsonWebToken token) throw Rejected();
            using var claims = JsonDocument.Parse(WebEncoders.Base64UrlDecode(token.EncodedPayload), jsonOptions);
            var fields = claims.RootElement;
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (!fields.TryGetProperty("nonce", out var nonce) || nonce.GetString() != flow.Nonce
                || !fields.TryGetProperty("iat", out var issued) || !issued.TryGetInt64(out var iat) || iat < now - 330 || iat > now + 30
                || token.Audiences.Count() != 1
                || fields.TryGetProperty("azp", out var party) && party.GetString() != provider.ClientId
                || !fields.TryGetProperty("sub", out var subject) || subject.GetString() is not { Length: > 0 and <= 255 } sub)
                throw Rejected();
            return sub;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or FormatException
            or SecurityTokenException or CryptographicException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw Rejected();
        }
    }
}
