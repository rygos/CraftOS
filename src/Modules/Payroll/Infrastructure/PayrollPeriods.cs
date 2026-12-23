using System.Data;
using System.Globalization;
using CraftOS.Context;
using CraftOS.Payroll.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Payroll;

public sealed class PayrollPeriods(PayrollDbContext db, ITenantGate gate, IPayrollPeriodScope access)
    : IPayrollPeriods
{
    public Task<PayrollReceipt> Receive(Guid tenant, Guid company, Guid branch, PayrollPeriod period, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "payroll.period_receive", actor =>
            actor.Can("payroll.periods.receive") && actor.Companies.Any(c => c.Id == company),
            async actor =>
            {
                // The caller holds the shared personnel lock through this independent commit.
                Validate(period);
                if (branch == Guid.Empty || !await access.CanReceive(tenant, company, branch, period.EmployeeId, ct))
                    throw Forbidden();
                var position = new InboxPosition(tenant, company, period.SeriesId, period.Id, period.Version,
                    period.PreviousId, InboxPosition.Bind(period.SeriesId, $"{period.EmployeeId:N}/{period.Month}"));
                var (replay, current) = await position.Accept(db, branch, ct);
                await access.CheckSession(ct);
                if (replay)
                {
                    var existing = await db.Set<ReceivedPeriod>().AsNoTracking().Where(p =>
                        p.TenantId == tenant && p.CompanyId == company && p.BranchId == branch && p.PeriodId == period.Id)
                        .Select(p => new { p.ReceiptId, p.ReceivedAt, p.Month, p.EmployeeId, p.Work, p.Travel, p.Break, p.Gaps })
                        .SingleOrDefaultAsync(ct) ?? throw Conflict();
                    if (existing.Month != period.Month || existing.EmployeeId != period.EmployeeId ||
                        existing.Work != period.Work || existing.Travel != period.Travel ||
                        existing.Break != period.Break || existing.Gaps != period.Gaps) throw Conflict();
                    await access.CheckSession(ct);
                    return new PayrollReceipt(existing.ReceiptId, period.Id, existing.ReceivedAt, current);
                }

                var received = await db.Database.SqlQueryRaw<DateTime>("SELECT clock_timestamp() AS \"Value\"").SingleAsync(ct);
                var id = Guid.CreateVersion7();
                db.Add(new ReceivedPeriod(tenant, company, branch, period.Id, id, received, actor.UserId,
                    actor.MembershipId, period.Month, period.EmployeeId, period.Work, period.Travel, period.Break, period.Gaps));
                await db.SaveChangesAsync(ct);
                await access.CheckSession(ct);
                return new PayrollReceipt(id, period.Id, received, true);
            }, ct, IsolationLevel.ReadCommitted);

    internal static void Validate(PayrollPeriod p)
    {
        if (p.EmployeeId == Guid.Empty || !DateOnly.TryParseExact(p.Month + "-01", "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var first) ||
            p.Work < 0 || p.Travel < 0 || p.Break < 0 || p.Gaps < 0 ||
            (decimal)p.Work + p.Travel + p.Break + p.Gaps >
                (DateTime.DaysInMonth(first.Year, first.Month) * 24L + 1) * TimeSpan.TicksPerHour)
            throw Conflict();
    }
}
