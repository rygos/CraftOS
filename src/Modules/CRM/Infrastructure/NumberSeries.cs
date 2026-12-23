using System.Data;
using System.Diagnostics;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

public sealed partial class CustomerService : ICrmNumberSeries
{
    private const string CustomerSeries = "customer";
    private const string PropertySeries = "property";
    private const string Manual = "manual";
    private const string Automatic = "automatic";
    private sealed record SeriesState(CrmSeriesFloor Floor, CrmSeriesEdition Edition);
    private sealed record NumberChoice(string Number, string Origin, long? Sequence = null, long? Edition = null);

    private static string NumberKind(string kind) => kind is CustomerSeries or PropertySeries ? kind : throw Invalid();
    private static bool CanConfigure(CustomerScope scope, string kind) => scope.Creator &&
        (kind == CustomerSeries ? scope.Rights.EditCustomers : scope.Rights.Properties.Edit);

    private async Task NumberLock(Guid tenant, string kind, CancellationToken ct)
    {
        try
        {
            await db.Database.ExecuteSqlAsync($"""
                SELECT pg_catalog.set_config('lock_timeout', '5s', true);
                SELECT pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtext('craftos.crm.number-series'),
                                                       pg_catalog.hashtext({tenant.ToString("N") + "/" + kind}))
                """, ct);
        }
        // Only this bounded number-lock wait is a CRM allocation conflict. Other
        // callbacks use InScope too: their SQLSTATE must reach the owning module
        // (e.g. the project period retry renews its authorization after 55P03).
        catch (Exception e) when (e.GetBaseException() is PostgresException { SqlState: "55P03" })
        {
            throw Conflict();
        }
    }

    private Task<SeriesState?> CurrentNumberSeries(Guid tenant, string kind, CancellationToken ct) =>
        (from floor in db.Set<CrmSeriesFloor>()
         join edition in db.Set<CrmSeriesEdition>() on new { floor.TenantId, floor.Kind, floor.Revision }
             equals new { edition.TenantId, edition.Kind, edition.Revision }
         where floor.TenantId == tenant && floor.Kind == kind
         select new SeriesState(floor, edition)).SingleOrDefaultAsync(ct);

    private IQueryable<string> Claims(Guid tenant, string kind) => kind == CustomerSeries
        ? db.Set<CustomerNumberClaim>().Where(x => x.TenantId == tenant).Select(x => x.Number)
        : db.Set<PropertyNumberClaim>().Where(x => x.TenantId == tenant).Select(x => x.Number);

    private static CrmNumberPattern Pattern(SeriesState state) => CrmNumberPattern.Validate(state.Edition.Pattern, state.Edition.Digits);

    private void Advance(SeriesState? state, long next)
    {
        if (state is null || state.Floor.Next == next) return;
        if (next < state.Floor.Next) throw Conflict();
        db.Entry(state.Floor).Property(x => x.Next).CurrentValue = next;
    }

    private async Task<NumberChoice> ChooseNumber(CustomerScope scope, string kind, string? requested,
        SeriesState? state, CancellationToken ct)
    {
        if (state?.Edition.Mode == Automatic)
        {
            if (requested is not null) throw Invalid();
            if (state.Floor.Next > CrmNumberPattern.MaxNumber) throw Conflict();
            var sequence = state.Floor.Next;
            var number = Pattern(state).Format(sequence);
            if (await Claims(scope.TenantId, kind).AnyAsync(x => x == number, ct)) throw Conflict();
            Advance(state, sequence + 1);
            return new(number, Automatic, sequence, state.Edition.Revision);
        }
        var manual = Number(requested);
        if (await Claims(scope.TenantId, kind).AnyAsync(x => x == manual, ct)) throw Conflict();
        if (state is not null) Advance(state, Pattern(state).Observe(state.Floor.Next, manual));
        return new(manual, Manual);
    }

    private void ClaimCustomer(CustomerScope scope, Guid id, NumberChoice value) =>
        db.Add(new CustomerNumberClaim(scope.TenantId, value.Number, id, value.Origin, scope.ActorId,
            DateTime.UtcNow, CustomerSeries, value.Sequence, value.Edition));

    private void ClaimProperty(CustomerScope scope, Guid id, NumberChoice value) =>
        db.Add(new PropertyNumberClaim(scope.TenantId, value.Number, id, value.Origin, scope.ActorId,
            DateTime.UtcNow, PropertySeries, value.Sequence, value.Edition));

    private Task<bool> IsAutomaticCustomer(Guid tenant, Guid id, CancellationToken ct) =>
        db.Set<CustomerNumberClaim>().AnyAsync(x => x.TenantId == tenant && x.CustomerId == id && x.Origin == Automatic, ct);

    public Task<CrmNumberSeriesView> NumberSeries(Guid tenantId, string kind, CancellationToken ct) =>
        SeriesScope(tenantId, kind, false, async scope => View(scope, kind,
            await CurrentNumberSeries(tenantId, kind, ct)), ct);

    private static CrmNumberSeriesView View(CustomerScope scope, string kind, SeriesState? state)
    {
        if (state is null) return new(kind, 0, Manual, kind == CustomerSeries ? "KD-{NR}" : "OB-{NR}",
            6, 1, null, CanConfigure(scope, kind));
        var next = state.Floor.Next;
        return new(kind, state.Edition.Revision, state.Edition.Mode, state.Edition.Pattern, state.Edition.Digits,
            next, state.Edition.Mode == Automatic && next <= CrmNumberPattern.MaxNumber ? Pattern(state).Format(next) : null,
            CanConfigure(scope, kind));
    }

    public Task<CrmNumberSeriesPreview> PreviewNumberSeries(Guid tenantId, string kind, SetCrmNumberSeries input, CancellationToken ct) =>
        SeriesScope(tenantId, kind, true, async scope =>
        {
            await NumberLock(tenantId, kind, ct);
            var state = await CurrentNumberSeries(tenantId, kind, ct);
            var plan = await Plan(scope, kind, input, state, false, ct);
            return plan.Preview;
        }, ct);

    public Task<CrmNumberSeriesView> ConfigureNumberSeries(Guid tenantId, string kind, SetCrmNumberSeries input, CancellationToken ct) =>
        SeriesScope(tenantId, kind, true, async scope =>
        {
            await NumberLock(tenantId, kind, ct);
            var state = await CurrentNumberSeries(tenantId, kind, ct);
            var plan = await Plan(scope, kind, input, state, true, ct);
            var reason = Text(input.Reason, 240) ?? throw Invalid();
            var revision = checked((state?.Edition.Revision ?? 0) + 1);
            var edition = new CrmSeriesEdition(tenantId, kind, revision, plan.Mode, plan.Pattern.Pattern,
                plan.Pattern.Digits, plan.Preview.Next, scope.ActorId, reason, DateTime.UtcNow);
            db.Add(edition);
            CrmSeriesFloor floor;
            if (state is null) db.Add(floor = new(tenantId, kind, revision, plan.Preview.Next));
            else
            {
                floor = state.Floor with { Revision = revision, Next = plan.Preview.Next };
                db.Entry(state.Floor).CurrentValues.SetValues(floor);
            }
            await db.SaveChangesAsync(ct);
            return View(scope, kind, new(floor, edition));
        }, ct);

    private async Task<(CrmNumberPattern Pattern, string Mode, CrmNumberSeriesPreview Preview)> Plan(CustomerScope scope,
        string kind, SetCrmNumberSeries input, SeriesState? state, bool commit, CancellationToken ct)
    {
        var revision = state?.Edition.Revision ?? 0;
        if (input.Revision != revision) throw Conflict();
        var mode = input.Mode is Manual or Automatic ? input.Mode : throw Invalid();
        var pattern = CrmNumberPattern.Validate(input.Pattern, input.Digits);
        // Scan only when configuring a format, in bounded pages under the type lock. A timeout does
        // not reserve a number. Existing operational writes maintain the floor incrementally.
        var minimum = state?.Floor.Next ?? 1;
        string? after = null;
        var started = Stopwatch.StartNew();
        while (true)
        {
            if (started.Elapsed > TimeSpan.FromSeconds(15)) throw new CustomerException(CustomerError.Unavailable);
            var query = Claims(scope.TenantId, kind);
            if (after is not null) query = query.Where(number => string.Compare(number, after) > 0);
            var page = await query.OrderBy(number => number).Take(256).ToArrayAsync(ct);
            foreach (var number in page) minimum = pattern.Observe(minimum, number);
            if (page.Length < 256) break;
            after = page[^1];
        }
        if (input.First is long first && first is < 1 or > CrmNumberPattern.MaxNumber) throw Invalid();
        var next = commit ? input.First is long chosen ? CrmNumberPattern.Forward(minimum, chosen) :
            mode == Manual ? minimum : throw Invalid() : Math.Max(minimum, input.First ?? minimum);
        if (commit && mode == Automatic && next > CrmNumberPattern.MaxNumber) throw Conflict();
        return (pattern, mode, new(revision, minimum, next, mode == Automatic && next <= CrmNumberPattern.MaxNumber ? pattern.Format(next) : null));
    }

    private Task<T> SeriesScope<T>(Guid tenant, string kind, bool configure, Func<CustomerScope, Task<T>> action, CancellationToken ct) =>
        InScope(tenant, async scope =>
        {
            _ = NumberKind(kind);
            if (kind == PropertySeries && !scope.Rights.Properties.Read || configure && !CanConfigure(scope, kind))
                throw Forbidden();
            var property = kind == PropertySeries ? configure ? "edit" : "read" : "none";
            await db.Database.ExecuteSqlAsync($"""
                SELECT pg_catalog.set_config('craftos.crm_properties', {property}, true),
                       pg_catalog.set_config('craftos.crm_number_admin', {(configure ? "owner" : "none")}, true)
                """, ct);
            return await action(scope);
        }, ct, IsolationLevel.ReadCommitted);
}
