namespace CraftOS.Payroll.Contracts.V1;

// Internal only. The source supplies actual durations and no remuneration rules.
public sealed record PayrollPeriod(Guid Id, Guid SeriesId, string Month, long Version, Guid? PreviousId,
    Guid EmployeeId, long Work, long Travel, long Break, long Gaps);
public sealed record PayrollReceipt(Guid Id, Guid PeriodId, DateTime ReceivedAt, bool Current);

public interface IPayrollPeriods
{
    Task<PayrollReceipt> Receive(Guid tenant, Guid company, Guid branch, PayrollPeriod period, CancellationToken ct);
}

public interface IPayrollPeriodScope
{
    Task CheckSession(CancellationToken ct);

    Task<bool> CanReceive(Guid tenant, Guid company, Guid branch, Guid employee, CancellationToken ct);
}
