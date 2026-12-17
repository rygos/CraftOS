namespace CraftOS.Tenancy.Contracts.V1;

public abstract record SetupChange(Guid? FlowId, long Version)
{
    public sealed record Company(Guid? FlowId, long Version, string? Name, string? LegalForm, string? Seat)
        : SetupChange(FlowId, Version);
    public sealed record Branch(Guid? FlowId, long Version, string? Name, string? Code, bool EnableNumbering)
        : SetupChange(FlowId, Version);
    public sealed record Complete(Guid? FlowId, long Version) : SetupChange(FlowId, Version);
}

public sealed record SetupState(bool HasCompany, Guid? FlowId, long Version, string? Name, string? LegalForm,
    string? Seat, string? BranchName, string? BranchCode, bool EnableNumbering, bool CanEnableNumbering, Guid? CompanyId);

public interface IInitialConfiguration
{
    Task<SetupState> Configure(Guid tenantId, SetupChange? change, CancellationToken ct);
}
