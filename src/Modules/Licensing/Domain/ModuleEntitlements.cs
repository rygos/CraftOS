namespace CraftOS.Licensing;

// Provisioned by the operator. Tenant administrators cannot add licenses through the settings API.
public sealed class ModuleEntitlements
{
    private readonly HashSet<(Guid Tenant, Guid Company, string Code)> grants = [];
    public bool LocalEdition { get; }

    public ModuleEntitlements(string? configuration, bool local)
    {
        LocalEdition = local;
        if (string.IsNullOrEmpty(configuration)) return;
        foreach (var item in configuration.Split(';'))
        {
            var fields = item.Split('/');
            if (fields.Length != 3 || !Guid.TryParseExact(fields[0], "D", out var tenant) || tenant == Guid.Empty
                || !Guid.TryParseExact(fields[1], "D", out var company) || company == Guid.Empty
                || fields[2] is not ("M36" or "M28") || !grants.Add((tenant, company, fields[2])))
                throw new FormatException("Invalid company module assignment");
        }
    }

    public bool Licensed(Guid tenantId, Guid companyId, string code) =>
        grants.Contains((tenantId, companyId, code)) || (LocalEdition && grants.Count == 0 && code == "M36");
}
