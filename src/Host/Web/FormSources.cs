using CraftOS.Automation;
using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class FormSources(IPublicationDirectory sources) : IFormSources
{
    public async Task<FormSource> Company(Guid tenantId, Guid companyId, Guid? headerId, CancellationToken ct)
    {
        var source = await sources.Publication(tenantId, companyId, headerId, ct);
        var row = source.Company;
        return new(row.Id, row.Name, row.LegalForm, row.Seat, source.Revision, source.Enabled,
            source.Letterheads.Select(h => new HeaderOption(h.Id, h.Lines)).ToArray());
    }
}

internal sealed class FormRules : IFormRules
{
    public string[] Variables(string body) => TemplateRules.Variables(body) ?? throw ModuleException.Invalid();
    public string Resolve(string body, IReadOnlyDictionary<string, string> values) =>
        TemplateRules.Resolve(body, values) ?? throw ModuleException.Invalid();
}
