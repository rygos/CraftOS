using CraftOS.Automation;
using CraftOS.Licensing;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class CompanyFeatures(ModuleEntitlements grants) : ICompanyFeatures
{
    public bool Licensed(Guid tenantId, Guid companyId, string code) => grants.Licensed(tenantId, companyId, code);
    public bool SyntheticProfiles => grants.LocalEdition;
}

internal sealed class SeriesPolicy : INumberRules
{
    public string? Prefix(string? value) => NumberRules.Prefix(value);
    public string? Format(string prefix, long sequence, string separator = "-", int digits = 6) =>
        NumberRules.Format(prefix, sequence, separator, digits);
}
