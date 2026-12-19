using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice : IInquiryDirectory
{
    public Task<DemandLine?> OpenDemand(Guid tenant, Guid company, Guid? id, CancellationToken ct) =>
        Scope<DemandLine?>(tenant, company, "prepare", async actor =>
        {
            if (!Rights(actor).Inquiries) throw Forbidden();
            if (id == null) return null;
            var origins = Rows<PurchaseOrigin>(tenant, company);
            var row = await Rows<PurchaseDemand>(tenant, company).SingleOrDefaultAsync(d => d.Id == id &&
                !origins.Any(l => l.DemandId == d.Id), ct) ?? throw Missing();
            return Decode<DemandLine>(row.Content);
        }, ct);

    public Task<PurchaseParty[]> Bidders(Guid tenant, Guid company, string[] numbers, CancellationToken ct) =>
        Scope(tenant, company, "prepare", async actor =>
        {
            if (!Rights(actor).Inquiries) throw Forbidden();
            var revisions = db.Set<SupplierRevision>().AsNoTracking().Where(v => v.TenantId == tenant);
            return await (from s in db.Set<Supplier>().AsNoTracking()
                join v in revisions on s.Id equals v.SupplierId
                where s.TenantId == tenant && numbers.Contains(s.Number) && v.Active &&
                    !revisions.Any(x => x.SupplierId == s.Id && x.Revision > v.Revision)
                orderby s.Number
                select new PurchaseParty(s.Id, s.Number, v.Name, v.Revision)).ToArrayAsync(ct);
        }, ct);
}
