using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

public sealed partial class TimeTrackingDbContext
{
    // Called under the same person lock and period_self scope as the monthly
    // preview. No card references or individual event payload leave this check.
    internal Task<bool> HasPendingStamp(Guid tenant, Guid company, Guid employee, PeriodRange range,
        CancellationToken ct) => Database.SqlQuery<bool>($"""
        SELECT EXISTS (
            SELECT 1 FROM time_tracking.stamp_event e
            WHERE e.tenant_id={tenant} AND e.company_id={company} AND e.employee_id={employee}
                AND NOT EXISTS (SELECT 1 FROM time_tracking.stamp_resolution r
                    WHERE r.tenant_id=e.tenant_id AND r.company_id=e.company_id
                        AND r.employee_id=e.employee_id AND r.case_id=e.case_id)
            GROUP BY e.case_id
            HAVING count(*) FILTER (WHERE action=1)>1 OR count(*) FILTER (WHERE action=4)>1
                OR min(utc_ticks) FILTER (WHERE action=1)>=max(utc_ticks) FILTER (WHERE action=4)
                OR min(utc_ticks)<min(utc_ticks) FILTER (WHERE action=1)
                OR max(utc_ticks)>max(utc_ticks) FILTER (WHERE action=4)
                OR (coalesce(min(utc_ticks) FILTER (WHERE action=1),0)<{range.End}
                    AND coalesce(max(utc_ticks) FILTER (WHERE action=4),3155378975999999999)>{range.Start}))
        AS "Value"
        """).SingleAsync(ct);
}
