using CraftOS.AssetManagement.Contracts.V1;
using CraftOS.Context;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.AssetManagement;

public sealed class AssetService(AssetManagementDbContext db, ITenantGate gate, IPropertyReferenceReader properties)
    : IAssetComponents
{
    private Task<T> Scope<T>(Guid tenantId, bool edit, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, edit ? "assets.edit" : "assets.read",
            a => a.Can("catalog.products.read") && a.Can("assets.components.read") &&
                a.Can("crm.customers.read") && a.Can("crm.properties.read") && (!edit || a.Can("assets.components.edit")),
            async actor =>
            {
                var admin = actor.Owner ? "yes" : "no";
                await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.asset_admin', {admin}, true)", ct);
                return await action(actor);
            }, ct);

    private static string Number(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 48 || !char.IsAsciiLetterOrDigit(value[0]) ||
            value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-' or '/'))) throw Invalid();
        return value.ToUpperInvariant();
    }

    private static string Name(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Length > 160 || value.Any(char.IsControl) ? throw Invalid() : value.Trim();

    private IQueryable<Equipment> Visible(ModuleActor actor) => db.Set<Equipment>().Where(e =>
        e.TenantId == actor.TenantId && (actor.Owner || e.OwnerMembershipId == actor.MembershipId));

    private async Task<Equipment> Get(ModuleActor actor, Guid id, CancellationToken ct) =>
        await Visible(actor).SingleOrDefaultAsync(e => e.Id == id, ct) ?? throw Missing();

    public Task<ComponentPage<EquipmentRow>> List(Guid tenantId, Guid? propertyId, Guid? after, CancellationToken ct) =>
        Scope(tenantId, false, async actor =>
        {
            var query = Visible(actor);
            if (propertyId is Guid property) query = query.Where(e => e.PropertyId == property);
            if (after is Guid cursor) query = query.Where(e => e.Id.CompareTo(cursor) > 0);
            var rows = await query.OrderBy(e => e.Id).Take(26)
                .Select(e => new EquipmentRow(e.Id, e.CustomerId, e.PropertyId, e.Number, e.Name)).ToArrayAsync(ct);
            return new ComponentPage<EquipmentRow>(rows.Take(25).ToArray(), rows.Length > 25 ? rows[24].Id : null);
        }, ct);

    public Task<EquipmentRow> Read(Guid tenantId, Guid equipmentId, CancellationToken ct) =>
        Scope(tenantId, false, async actor =>
        {
            var row = await Get(actor, equipmentId, ct);
            return new EquipmentRow(row.Id, row.CustomerId, row.PropertyId, row.Number, row.Name);
        }, ct);

    public async Task<EquipmentRow> Register(Guid tenantId, NewEquipment input, CancellationToken ct)
    {
        var property = await properties.Resolve(tenantId, input.CustomerId, input.PropertyId, ct);
        if (property.TenantId != tenantId || property.PropertyId != input.PropertyId || property.CustomerId != input.CustomerId)
            throw Missing();
        return await Scope(tenantId, true, async actor =>
        {
            var row = new Equipment(tenantId, Guid.CreateVersion7(), property.CustomerId, property.PropertyId,
                Number(input.Number), Name(input.Name), actor.MembershipId, actor.UserId, DateTime.UtcNow);
            db.Add(row);
            await db.SaveChangesAsync(ct);
            return new EquipmentRow(row.Id, row.CustomerId, row.PropertyId, row.Number, row.Name);
        }, ct);
    }

    private IQueryable<SparePosition> Components(Guid tenantId, Guid equipmentId) =>
        db.Set<SparePosition>().Where(p => p.TenantId == tenantId && p.EquipmentId == equipmentId);

    private static PositionRow Row(SparePosition p) => new(p.Id, p.EquipmentId, p.Number, p.Name,
        p.VariantId, p.InstalledLabelId, p.InstalledVariantId, p.Batch, p.Serial, p.Revision);

    public Task<ComponentPage<PositionRow>> Positions(Guid tenantId, Guid equipmentId, Guid? after, CancellationToken ct) =>
        Scope(tenantId, false, async actor =>
        {
            await Get(actor, equipmentId, ct);
            var query = Components(tenantId, equipmentId);
            if (after is Guid cursor) query = query.Where(p => p.Id.CompareTo(cursor) > 0);
            var rows = await query.AsNoTracking().OrderBy(p => p.Id).Take(26).ToArrayAsync(ct);
            return new ComponentPage<PositionRow>(rows.Take(25).Select(Row).ToArray(), rows.Length > 25 ? rows[24].Id : null);
        }, ct);

    private async Task CheckProperty(Guid tenantId, Guid equipmentId, CancellationToken ct)
    {
        var item = await Scope(tenantId, true, actor => Get(actor, equipmentId, ct), ct);
        await properties.Resolve(tenantId, item.CustomerId, item.PropertyId, ct);
    }

    public async Task<PositionRow> Add(Guid tenantId, Guid equipmentId, NewPosition input, CancellationToken ct)
    {
        await CheckProperty(tenantId, equipmentId, ct);
        return await Scope(tenantId, true, async actor =>
        {
            await Get(actor, equipmentId, ct);
            if (input.VariantId == Guid.Empty) throw Invalid();
            var position = new SparePosition(tenantId, Guid.CreateVersion7(), equipmentId, Number(input.Number),
                Name(input.Name), input.VariantId, null, null, null, null, 1, actor.UserId, DateTime.UtcNow);
            db.Add(position);
            await db.SaveChangesAsync(ct);
            return Row(position);
        }, ct);
    }

    private async Task<SparePosition> Position(ModuleActor actor, Guid equipmentId, Guid positionId, CancellationToken ct)
    {
        await Get(actor, equipmentId, ct);
        return await Components(actor.TenantId, equipmentId).SingleOrDefaultAsync(p => p.Id == positionId, ct) ?? throw Missing();
    }

    public Task<PositionRow> GetForEdit(Guid tenantId, Guid equipmentId, Guid positionId, CancellationToken ct) =>
        Scope(tenantId, true, async actor => Row(await Position(actor, equipmentId, positionId, ct)), ct);

    public async Task<PositionRow> Install(Guid tenantId, Guid equipmentId, Guid positionId, ComponentSelection input,
        CancellationToken ct)
    {
        await CheckProperty(tenantId, equipmentId, ct);
        return await Scope(tenantId, true, async actor =>
        {
            var item = await Position(actor, equipmentId, positionId, ct);
            if (item.VariantId != input.ExpectedVariant || item.Revision != input.Revision) throw Conflict();
            if (item.InstalledLabelId == input.LabelId) return Row(item);
            db.Entry(item).CurrentValues.SetValues(item with
            {
                InstalledVariantId = input.VariantId,
                InstalledLabelId = input.LabelId,
                Serial = input.Serial,
                Batch = input.Batch,
                Revision = checked(item.Revision + 1)
            });
            db.Add(new ComponentChange(tenantId, item.Id, item.Revision, input.LabelId, input.VariantId,
                actor.UserId, DateTime.UtcNow));
            await db.SaveChangesAsync(ct);
            return Row(item);
        }, ct);
    }
}
