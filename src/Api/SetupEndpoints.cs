using System.Text.Json.Serialization;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public sealed record SetupPage(string Step, Guid? FlowId, long Version, string? Name, string? LegalForm, string? Seat,
    string? BranchName, string? BranchCode, bool EnableNumbering, bool CanEnableNumbering, Guid? CompanyId);

public interface ISetupWizard
{
    Task<SetupPage> Open(Guid tenantId, SetupChange? change, CancellationToken ct);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FirstCompany(Guid? FlowId, [property: JsonRequired] long Version, string? Name, string? LegalForm, string? Seat);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FirstBranch(Guid FlowId, [property: JsonRequired] long Version, string? Name, string? Code,
    [property: JsonRequired] bool EnableNumbering);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetupConfirmation(Guid FlowId, [property: JsonRequired] long Version);

public static class SetupEndpoints
{
    public static void MapSetupWizard(this IEndpointRouteBuilder endpoints)
    {
        var setup = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/setup")
            .WithTags("Setup").WithMetadata(new AccountAccess());
        setup.MapGet("", (Guid tenantId, ISetupWizard wizard, CancellationToken ct) => wizard.Open(tenantId, null, ct));
        setup.MapPut("/company", (Guid tenantId, FirstCompany body, ISetupWizard wizard, CancellationToken ct) =>
            wizard.Open(tenantId, new SetupChange.Company(body.FlowId, body.Version, body.Name, body.LegalForm, body.Seat), ct));
        setup.MapPut("/branch", (Guid tenantId, FirstBranch body, ISetupWizard wizard, CancellationToken ct) =>
            wizard.Open(tenantId, new SetupChange.Branch(body.FlowId, body.Version, body.Name, body.Code, body.EnableNumbering), ct));
        setup.MapPost("/complete", (Guid tenantId, SetupConfirmation body, ISetupWizard wizard, CancellationToken ct) =>
            wizard.Open(tenantId, new SetupChange.Complete(body.FlowId, body.Version), ct));
    }
}
