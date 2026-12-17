namespace CraftOS.Identity.Contracts.V1;

public sealed record ExternalOption(string Id, string Name, string Kind);
public sealed record SignInRedirect(string Url, string Correlation);
public sealed record ExternalConfirmation(string ReturnUrl, string Ticket);

public interface IExternalSignIn
{
    ExternalOption[] List();
    SignInRedirect Start(string? id, string origin);
    Task<ExternalConfirmation> Confirm(string id, bool saml, string origin, string? correlation, string? state,
        string? value, string? issuer, CancellationToken ct);
    Task<SignedIn> Finish(string? ticket, string origin, string? device, string? code, CancellationToken ct);
    Task<SignedIn> Directory(string? id, string? login, string? password, string? device, string? code, CancellationToken ct);
}
