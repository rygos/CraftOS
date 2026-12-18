using CraftOS.Identity.Contracts.V1;
using CraftOS.Inventory.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using CraftOS.Purchasing.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class WarehouseSources(IOrganizations organizations, IPersonalMembership membership,
    IAccountRegistry accounts, RequestActor actor, ISuppliers suppliers, IOrderRegister orders) : IWarehouseSources
{
    public async Task<WarehouseBranch[]> Branches(Guid tenant, Guid company, CancellationToken ct)
    {
        var organization = await organizations.ReadOrganization(tenant, company, ct);
        return organization.Selected?.Branches.Select(b => new WarehouseBranch(b.Id, b.Code, b.Name)).ToArray() ?? [];
    }

    public async Task<WarehouseMember[]> Members(Guid tenant, Guid company, CancellationToken ct)
    {
        var staff = await membership.MembersOfCompany(tenant, company, ct);
        var names = await accounts.ActiveNames(actor.UserId, staff.Select(m => m.UserId).ToArray(), ct);
        return staff.Where(m => names.ContainsKey(m.UserId))
            .Select(m => new WarehouseMember(m.MembershipId, m.UserId, names[m.UserId]))
            .OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task<StockAssignment> Order(Guid tenant, Guid company, MovementOrder order, CancellationToken ct)
    {
        var entry = await orders.Read(tenant, order.CustomerId, order.OrderId, ct);
        if (entry.CompanyId != company) throw CraftOS.Context.ModuleException.Missing();
        return new(entry.CustomerId, entry.Id, entry.Number);
    }

    public async Task<Consignor> Supplier(Guid tenant, Guid supplier, CancellationToken ct)
    {
        var master = await suppliers.Read(tenant, supplier, ct);
        var details = master.Versions[0].Details;
        return new(master.Id, master.Number, details.Name!, details.Active == true);
    }
}
