using CraftOS.AssetManagement.Contracts.V1;
using CraftOS.Context;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Documents.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class DocumentTargets(ICustomers customers, IPropertyReferenceReader properties,
    IProjectDirectory projects, IAssetComponents assets, ITenants tenants) : IDocumentTargets
{
    public async Task<DocumentLabels?> Describe(Guid tenantId, DocumentLinks links, bool requireActive, CancellationToken ct)
    {
        try
        {
            string customer;
            string? propertyName = null;
            string? projectName = null;
            string? equipmentName = null;
            if (links.PropertyId is Guid property)
            {
                var place = await properties.Resolve(tenantId, links.CustomerId, property, ct);
                if (place.TenantId != tenantId || place.CustomerId != links.CustomerId || place.PropertyId != property)
                    return null;
                customer = place.CustomerNumber + " · " + place.CustomerName;
                propertyName = place.PropertyNumber + " · " + place.PropertyName;
            }
            else
            {
                var detail = await customers.Read(tenantId, links.CustomerId, ct);
                var client = detail.MergedInto ?? detail.Customer;
                if (requireActive && client.Archived) return null;
                customer = client.Number + " · " + client.Name;
            }
            if (links.ProjectId is Guid project)
            {
                var record = await projects.Project(tenantId, links.CustomerId, project, links.PropertyId, ct);
                if (record.CustomerId != links.CustomerId || record.Id != project) return null;
                projectName = record.Number + " · " + record.Name;
            }
            if (links.EquipmentId is Guid equipment)
            {
                var unit = await assets.Read(tenantId, equipment, ct);
                if (unit.Id != equipment || unit.PropertyId != links.PropertyId || unit.CustomerId != links.CustomerId)
                    return null;
                equipmentName = unit.Number + " · " + unit.Name;
            }
            return new(customer, propertyName, projectName, equipmentName);
        }
        catch (CustomerException e) when (e.Error is CustomerError.NotFound or CustomerError.Forbidden or CustomerError.Conflict)
        {
            return null;
        }
        catch (ModuleException e) when (e.Failure is Failure.NotFound or Failure.Forbidden)
        {
            return null;
        }
    }

    public Task<Guid> Responsible(Guid tenantId, Guid userId, CancellationToken ct) =>
        tenants.WithMemberDirectory(tenantId, users => Task.FromResult(
            users.TryGetValue(userId, out var membership) ? membership : throw ModuleException.Missing()), ct);
}
