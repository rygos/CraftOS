using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook
{
    private async Task<HeldStock[]> FindHolds(Guid tenant, Guid company, Guid id, Guid? reservation,
        string? number, bool closed, Guid? after, CancellationToken ct)
    {
        var holds = Rows<MaterialHold>(tenant, company).Where(h => h.AccountId == id);
        if (reservation is Guid key) holds = holds.Where(h => h.ReservationId == key);
        if (after is Guid cursor) holds = holds.Where(h => h.ReservationId.CompareTo(cursor) < 0);
        var links = Rows<MaterialOrder>(tenant, company).Where(o => o.AccountId == id);
        if (number != null)
        {
            var filter = Text(number, 80).ToUpperInvariant();
            links = links.Where(o => o.Number == filter);
        }
        var totals = holds.GroupBy(h => h.ReservationId).Select(g => new
        {
            Id = g.Key,
            Revision = g.Max(h => h.Revision),
            Held = g.Sum(h => h.Delta),
            Picked = g.Sum(h => h.PickedDelta),
            Issued = g.Sum(h => h.Action == "issue" ? -h.Delta : 0m)
        });
        var rows = await (from start in holds
                          join order in links on start.RequestId equals order.RequestId
                          join total in totals on start.ReservationId equals total.Id
                          where start.Revision == 1 && (reservation != null || closed == (total.Held == 0))
                          orderby start.ReservationId descending
                          select new { Start = start, Order = order, total.Revision, total.Held, total.Picked, total.Issued })
            .Take(26).ToArrayAsync(ct);
        return rows.Select(row => new HeldStock(row.Start.ReservationId, row.Revision, row.Start.PlaceId,
            OrderInfo(row.Order), Format(row.Held), row.Start.Serial, row.Start.Batch, Format(row.Start.Delta),
            Format(row.Picked), Format(row.Issued), Format(row.Start.Delta - row.Held - row.Issued),
            row.Start.Reason, row.Start.OccurredAt)).ToArray();
    }

    private async Task<HeldStock> Held(Guid tenant, Guid company, Guid id, Guid reservation,
        StockAssignment? order, CancellationToken ct)
    {
        var current = (await FindHolds(tenant, company, id, reservation, null, false, null, ct))
            .SingleOrDefault() ?? throw Missing();
        if (order != null && current.Order != order) throw Conflict();
        return current;
    }

    public Task<ReservationPage> Reservations(Guid tenant, Guid company, Guid id, string? order, bool closed,
        Guid? after, CancellationToken ct) => Scope(tenant, company, "read", async actor =>
    {
        if (!Permissions(actor).Reserve) throw Forbidden();
        await Current(tenant, company, id, ct);
        var rows = await FindHolds(tenant, company, id, null, order, closed, after, ct);
        return new ReservationPage(rows.Take(25).ToArray(), rows.Length > 25 ? rows[24].Id : null);
    }, ct);

    public Task<ReservationHistory> Reservation(Guid tenant, Guid company, Guid id, Guid reservation, long? before,
        CancellationToken ct) => Scope(tenant, company, "read", async actor =>
    {
        if (!Permissions(actor).Reserve) throw Forbidden();
        if (before is <= 0) throw Invalid();
        var current = await Held(tenant, company, id, reservation, null, ct);
        var steps = Rows<MaterialHold>(tenant, company)
            .Where(h => h.AccountId == id && h.ReservationId == reservation);
        if (before is long cursor) steps = steps.Where(h => h.Revision < cursor);
        var rows = await steps.OrderByDescending(h => h.Revision).Take(26).ToArrayAsync(ct);
        var issues = rows.Where(h => h.Action == "issue").Select(h => h.RequestId).ToArray();
        var movements = await Rows<StockEntry>(tenant, company)
            .Where(e => e.AccountId == id && issues.Contains(e.RequestId))
            .ToDictionaryAsync(e => e.RequestId, e => e.Sequence, ct);
        if (issues.Length != movements.Count) throw Unavailable();
        return new ReservationHistory(current, rows.Take(25).Select(h => new ReservationStep(h.Revision,
            h.Action, Format(Math.Abs(h.Delta == 0 ? h.PickedDelta : h.Delta)), h.Reason, h.ActorId,
            h.OccurredAt, h.Action == "issue" ? movements[h.RequestId] : null)).ToArray(),
            rows.Length > 25 ? rows[24].Revision : null);
    }, ct);
}
