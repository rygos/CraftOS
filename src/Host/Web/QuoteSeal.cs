using System.Security.Cryptography;
using CraftOS.Context;
using CraftOS.Sales.Contracts.V1;
using Microsoft.AspNetCore.DataProtection;

namespace CraftOS.Host;

internal sealed class QuoteSeal(IDataProtectionProvider keys) : IQuoteSeal
{
    private IDataProtector For(Guid tenant, Guid release, Guid user) =>
        keys.CreateProtector("CraftOS.Sales.Acceptance.v1", tenant.ToString("D"), release.ToString("D"), user.ToString("D"));

    public string Protect(Guid tenant, Guid release, Guid user, string content) =>
        For(tenant, release, user).Protect(content);

    public string Unprotect(Guid tenant, Guid release, Guid user, string content)
    {
        try { return For(tenant, release, user).Unprotect(content); }
        catch (CryptographicException) { throw ModuleException.Unavailable(); }
    }
}
