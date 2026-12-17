using System.Collections.Specialized;
using System.Security.Cryptography.Xml;
using ITfoxtec.Identity.Saml2;
using ITfoxtec.Identity.Saml2.Schemas;
using Microsoft.IdentityModel.Tokens.Saml2;

namespace CraftOS.Identity;

public sealed partial class ExternalSignIn
{
    private static Saml2Configuration SamlOptions(Provider provider) => new()
    {
        Issuer = provider.ClientId, SingleSignOnDestination = provider.Endpoint,
        AllowedIssuer = provider.Issuer, AllowedAudienceUris = [provider.ClientId!],
        AudienceRestricted = true, SignatureValidationAlgorithms = [SignedXml.XmlDsigRSASHA256Url],
        XmlCanonicalizationValidationMethods = [SignedXml.XmlDsigExcC14NTransformUrl]
    };

    private string SamlStart(Provider provider, string relay)
    {
        var request = new Saml2AuthnRequest(SamlOptions(provider))
        {
            Id = new Saml2Id("_" + relay), AssertionConsumerServiceUrl = new Uri(Callback(provider)),
            ProtocolBinding = new Uri("urn:oasis:names:tc:SAML:2.0:bindings:HTTP-POST")
        };
        var binding = new Saml2RedirectBinding { RelayState = relay };
        binding.Bind(request);
        return binding.RedirectLocation.AbsoluteUri;
    }

    private string SamlSubject(Provider provider, string state, string value)
    {
        if (value.Length > 131072) throw Rejected();
        using var certificate = provider.SigningCertificate();
        var config = SamlOptions(provider);
        config.SignatureValidationCertificates = [certificate];
        var response = new Saml2AuthnResponse(config);
        var binding = new Saml2PostBinding();
        var request = new ITfoxtec.Identity.Saml2.Http.HttpRequest
        {
            Method = "POST", Binding = binding, Form = new NameValueCollection
            {
                ["SAMLResponse"] = value, ["RelayState"] = state
            }
        };
        try
        {
            binding.Unbind(request, response);
        }
        // The binding reports malformed input and invalid signatures through several library-specific exception families.
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
        {
            throw Rejected();
        }
        var now = DateTime.UtcNow;
        var assertion = response.Saml2SecurityToken?.Assertion;
        var expected = "_" + state;
        var destination = Callback(provider);
        if (response.Status != Saml2StatusCodes.Success || response.Issuer != provider.Issuer
            || response.InResponseTo?.Value != expected || response.Destination?.AbsoluteUri != destination
            || assertion?.Issuer?.Value != provider.Issuer || assertion?.Subject?.NameId is not { } name
            || name.Format?.AbsoluteUri != "urn:oasis:names:tc:SAML:2.0:nameid-format:persistent"
            || assertion.IssueInstant < now.AddMinutes(-5) || assertion.IssueInstant > now.AddSeconds(30)
            || assertion.Conditions?.NotBefore is not DateTime start || start > now.AddSeconds(30)
            || assertion.Conditions.NotOnOrAfter is not DateTime end || end <= now
            || assertion.Conditions.AudienceRestrictions.Count == 0
            || assertion.Conditions.AudienceRestrictions.Any(r => !r.Audiences.Contains(provider.ClientId!))
            || !assertion.Statements.OfType<Saml2AuthenticationStatement>().Any()
            || assertion.Subject.SubjectConfirmations.Count != 1) throw Rejected();
        var confirmation = assertion.Subject.SubjectConfirmations.Single();
        var data = confirmation.SubjectConfirmationData;
        if (confirmation.Method?.AbsoluteUri != "urn:oasis:names:tc:SAML:2.0:cm:bearer"
            || data?.Recipient?.AbsoluteUri != destination || data.InResponseTo?.Value != expected
            || data.NotOnOrAfter is not DateTime expires || expires <= now || data.NotBefore.HasValue) throw Rejected();
        return name.Value;
    }
}
