using System.Data;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.Postgres;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed class SupplierDirectory(PurchasingDbContext db, ITenantGate gate, SupplierArticles articles,
    TimeProvider clock) : ISuppliers
{
    private static SupplierRights Rights(ModuleActor actor)
    {
        var contracts = actor.Can("purchasing.agreements.read");
        return new(actor.Can("purchasing.suppliers.edit"), actor.Can("purchasing.reviews.edit"),
            contracts, contracts && actor.Can("purchasing.agreements.edit"), actor.Can("catalog.products.read"));
    }

    private static bool Allowed(ModuleActor actor, string operation, Guid? company)
    {
        if (!actor.Can("purchasing.suppliers.read") ||
            company.HasValue && !actor.Companies.Any(c => c.Id == company)) return false;
        var rights = Rights(actor);
        return operation switch
        {
            "read" => true,
            "article" => rights.Catalog,
            "register" or "update" => rights.Edit,
            "profile" => company.HasValue,
            "rate" => company.HasValue && rights.Rate,
            "agree" => company.HasValue && rights.EditAgreements,
            _ => false
        };
    }

    private Task<T> Scope<T>(Guid tenant, string operation, Func<ModuleActor, Task<T>> action,
        CancellationToken ct, Guid? company = null, Guid? writeSupplier = null)
    {
        return db.RunScoped(gate, tenant, "purchasing." + operation, actor => Allowed(actor, operation, company),
            async actor =>
            {
                if (company.HasValue)
                    await db.Database.ExecuteSqlAsync($"""
                        SELECT set_config('craftos.company_id', {company.Value.ToString()}, true),
                               set_config('craftos.read_supplier_terms', {(Rights(actor).ReadAgreements ? "yes" : "no")}, true)
                        """, ct);
                if (writeSupplier.HasValue)
                {
                    // A change of status must serialize with reviews and overlapping contracts in every company.
                    var key = $"{tenant:N}/{writeSupplier:N}";
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.supplier'), hashtext({key}))", ct);
                }
                return await action(actor);
            }, ct, writeSupplier.HasValue ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead);
    }

    private IQueryable<Supplier> Suppliers(Guid tenant) =>
        db.Set<Supplier>().AsNoTracking().Where(s => s.TenantId == tenant);

    private IQueryable<SupplierRevision> Versions(Guid tenant, Guid id) =>
        db.Set<SupplierRevision>().AsNoTracking().Where(x => x.TenantId == tenant && x.SupplierId == id)
            .OrderByDescending(x => x.Revision);

    private IQueryable<SupplierReview> Reviews(Guid tenant, Guid company, Guid id) =>
        db.Set<SupplierReview>().AsNoTracking()
            .Where(x => x.TenantId == tenant && x.CompanyId == company && x.SupplierId == id)
            .OrderByDescending(x => x.Revision);

    private static T Decode<T>(string text) where T : class => JsonSerializer.Deserialize<T>(text) ?? throw Unavailable();

    private async Task<AgreementVersion[]> Agreements(Guid tenant, Guid company, Guid id, CancellationToken ct)
    {
        var rows = await db.Set<SupplierContract>().AsNoTracking()
            .Where(x => x.TenantId == tenant && x.CompanyId == company && x.SupplierId == id)
            .OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Reference).ThenByDescending(x => x.Revision)
            .Select(x => x.Content).ToArrayAsync(ct);
        return rows.Select(Decode<AgreementVersion>).ToArray();
    }

    private async Task<SupplierMaster> Master(Guid tenant, Guid id, CancellationToken ct)
    {
        var row = await Suppliers(tenant).SingleOrDefaultAsync(s => s.Id == id, ct) ?? throw Missing();
        var versions = await Versions(tenant, id).Select(v => v.Content).ToArrayAsync(ct);
        if (versions.Length == 0) throw Unavailable();
        return new(id, row.Number, versions.Select(Decode<SupplierVersion>).ToArray());
    }

    public Task<SupplierIndex> List(Guid tenant, string? term, Guid? after, CancellationToken ct) =>
        Scope(tenant, "read", async actor =>
        {
            var revisions = db.Set<SupplierRevision>().AsNoTracking().Where(v => v.TenantId == tenant);
            var search = string.IsNullOrEmpty(term) ? "" : Text(term, 140).ToUpperInvariant();
            var rows = await (from s in Suppliers(tenant)
                join v in revisions on s.Id equals v.SupplierId
                where (after == null || s.Id.CompareTo(after.Value) > 0) &&
                    !revisions.Any(x => x.SupplierId == s.Id && x.Revision > v.Revision) &&
                    (search == "" || s.Number.Contains(search) || v.Name.ToUpper().Contains(search) ||
                        v.City.ToUpper().Contains(search))
                orderby s.Id
                select new SupplierSummary(s.Id, s.Number, v.Name, v.City, v.Active)).Take(26).ToArrayAsync(ct);
            return new SupplierIndex(actor.Companies.Select(c => new BuyerCompany(c.Id, c.Name)).ToArray(), Rights(actor),
                BusinessDay(clock.GetUtcNow().UtcDateTime), rows.Take(25).ToArray(), rows.Length > 25 ? rows[24].Id : null);
        }, ct);

    public Task<SupplierMaster> Read(Guid tenant, Guid id, CancellationToken ct) =>
        Scope(tenant, "read", _ => Master(tenant, id, ct), ct);

    private async Task<SupplierSummary> Save(Supplier supplier, SupplierVersion version, CancellationToken ct)
    {
        var details = version.Details;
        var row = new SupplierRevision(supplier.TenantId, supplier.Id, version.Revision, details.Name!, details.City!,
            details.Active == true, JsonSerializer.Serialize(version), version.Actor, version.RecordedAt);
        db.Add(row);
        await db.SaveChangesAsync(ct);
        return new(supplier.Id, supplier.Number, row.Name, row.City, row.Active);
    }

    public Task<SupplierSummary> Register(Guid tenant, AddSupplier input, CancellationToken ct) =>
        Scope(tenant, "register", actor =>
        {
            var row = new Supplier(tenant, Guid.CreateVersion7(), Number(input.Number), actor.UserId, clock.GetUtcNow().UtcDateTime);
            var version = new SupplierVersion(1, Details(input.Details), null, actor.UserId, row.OccurredAt);
            db.Add(row);
            return Save(row, version, ct);
        }, ct);

    public Task<SupplierSummary> Update(Guid tenant, Guid id, UpdateSupplier input, CancellationToken ct) =>
        Scope(tenant, "update", async actor =>
        {
            var supplier = await Suppliers(tenant).SingleOrDefaultAsync(s => s.Id == id, ct) ?? throw Missing();
            var previous = await Versions(tenant, id).FirstAsync(ct);
            if (previous.Revision != input.Revision) throw Conflict();
            var version = new SupplierVersion(input.Revision + 1, Details(input.Details), Text(input.Reason, 300),
                actor.UserId, clock.GetUtcNow().UtcDateTime);
            if (version.Details == Decode<SupplierVersion>(previous.Content).Details) throw Invalid();
            return await Save(supplier, version, ct);
        }, ct, writeSupplier: id);

    public Task<SupplierProfile> Profile(Guid tenant, Guid company, Guid id, DateOnly on, CancellationToken ct) =>
        Scope(tenant, "profile", async actor =>
        {
            Date(on);
            var master = await Master(tenant, id, ct);
            var rows = await Reviews(tenant, company, id).Select(x => x.Content).ToArrayAsync(ct);
            var reviews = rows.Select(Decode<SupplierRating>).ToArray();
            SupplierAgreements? agreements = null;
            if (Rights(actor).ReadAgreements)
            {
                var history = await Agreements(tenant, company, id, ct);
                agreements = new(master.Versions[0].Details.Active == true ? Effective(history, on) : null, history);
            }
            return new SupplierProfile(id, master.Number, company, on, master.Versions, RatedOn(reviews, on), reviews, agreements);
        }, ct, company);

    public Task<SupplierRating> Rate(Guid tenant, Guid company, Guid id, RateSupplier input, CancellationToken ct) =>
        Scope(tenant, "rate", async actor =>
        {
            var latest = await Versions(tenant, id).FirstOrDefaultAsync(ct) ?? throw Missing();
            if (!latest.Active) throw Conflict();
            var current = await Reviews(tenant, company, id).Select(r => r.Revision).FirstOrDefaultAsync(ct);
            if (input.Revision != current) throw Conflict();
            var now = clock.GetUtcNow().UtcDateTime;
            var version = Rating(input, BusinessDay(now), actor.UserId, now);
            db.Add(new SupplierReview(tenant, company, id, version.Revision, JsonSerializer.Serialize(version), actor.UserId, now));
            await db.SaveChangesAsync(ct);
            return version;
        }, ct, company, id);

    public Task<AgreementVersion> Agree(Guid tenant, Guid company, Guid id, SetAgreement input, CancellationToken ct) =>
        Scope(tenant, "agree", async actor =>
        {
            var latest = await Versions(tenant, id).FirstOrDefaultAsync(ct) ?? throw Missing();
            if (!latest.Active && input.Withdrawn != true) throw Conflict();
            var history = await Agreements(tenant, company, id, ct);
            var version = Agreement(input, history, actor.UserId, clock.GetUtcNow().UtcDateTime);
            db.Add(new SupplierContract(tenant, company, id, version.Reference, version.Revision,
                JsonSerializer.Serialize(version), actor.UserId, version.RecordedAt));
            await db.SaveChangesAsync(ct);
            return version;
        }, ct, company, id);

    public async Task<SupplyItem> Article(Guid tenant, Guid id, string number, CancellationToken ct)
    {
        var supplier = await Scope(tenant, "article", async _ =>
            await Suppliers(tenant).SingleOrDefaultAsync(s => s.Id == id, ct) ?? throw Missing(), ct);
        return await articles.Find(tenant, supplier.Number, number, ct);
    }
}
