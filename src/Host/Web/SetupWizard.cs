using CraftOS.Api;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class SetupWizard(IInitialConfiguration configuration) : ISetupWizard
{
    public async Task<SetupPage> Open(Guid tenantId, SetupChange? change, CancellationToken ct)
    {
        var state = await configuration.Configure(tenantId, change, ct);
        var step = state switch
        {
            { CompanyId: not null } => "completed",
            { HasCompany: true } => "existing",
            { FlowId: null } => "company",
            { BranchCode: null } => "branch",
            _ => "review"
        };
        return new(step, state.FlowId, state.Version, state.Name, state.LegalForm, state.Seat, state.BranchName,
            state.BranchCode, state.EnableNumbering, state.CanEnableNumbering, state.CompanyId);
    }
}
