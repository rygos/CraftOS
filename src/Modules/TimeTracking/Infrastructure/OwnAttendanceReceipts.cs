using System.Data;
using CraftOS.Context;
using CraftOS.Postgres;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

// Unregistered until its migration, exact RLS readiness and restore tests exist.
// Identity authority wraps this entire destination transaction; neither a
// captured operation nor an old receipt supplies current action rights.
public sealed class OwnAttendanceReceipts(TimeTrackingDbContext db, ITenantGate gate, IOwnAttendanceGuard guard)
    : IOwnAttendanceReceipts
{
    public Task<OwnAttendanceDeliveryResult> Deliver(Guid tenant, Guid company, DeliverOwnAttendance input, CancellationToken ct)
    {
        if (input.Time is not { Intervals.Length: > 0 and <= OwnAttendanceOperation.MaxIntervals } time ||
            input.PublicKey is not { Length: 91 } || input.Signature is not { Length: >= 8 and <= 72 } ||
            input.CurrentRevision < input.CaptureRevision)
            throw Invalid();
        OwnAttendanceOperation operation;
        try
        {
            // Same parser as the web service; the typed domain also rejects
            // noncanonical order rather than sorting the signed payload.
            operation = new(new(tenant, company, input.UserId, input.MembershipId, input.DeviceId), time.RequestId,
                input.CaptureRevision, input.ExpectedVersion, OwnTimeRules.Instant(input.CapturedAt),
                OwnTimeRules.Instant(time.Start), OwnTimeRules.Instant(time.End), time.Intervals!.Select(OwnTimeRules.Interval));
        }
        catch (ArgumentException) { throw Invalid(); }
        var digest = operation.Digest();
        var digestHex = Convert.ToHexString(digest);
        var check = new OwnAttendanceDeliveryCheck(tenant, company, input.UserId, input.MembershipId, input.DeviceId,
            input.CaptureRevision, input.CurrentRevision, operation.Start, operation.End, operation.CapturedAt, digest,
            input.PublicKey.ToArray(), input.Signature.ToArray());
        return guard.WithDelivery(check, authority => Apply(operation, digestHex, authority, ct), ct);
    }

    private Task<OwnAttendanceDeliveryResult> Apply(OwnAttendanceOperation operation, string digest,
        OwnAttendanceAuthority authority, CancellationToken ct)
    {
        var scope = operation.Scope;
        var employee = authority.EmployeeId;
        if (authority.UserId != scope.UserId || authority.MembershipId != scope.MembershipId || employee == Guid.Empty)
            throw Forbidden();
        return db.RunScoped(gate, scope.TenantId, "time_tracking.mobile_receipt",
            actor => actor.UserId == scope.UserId && actor.MembershipId == scope.MembershipId &&
                OwnTimeRules.Allowed(actor, scope.CompanyId, true), async _ =>
            {
                await db.Database.ExecuteSqlAsync($"""
                    SELECT pg_catalog.set_config('craftos.company_id', {scope.CompanyId.ToString()}, true),
                           pg_catalog.set_config('craftos.employee_id', {employee.ToString()}, true),
                           pg_catalog.set_config('craftos.mobile_device', {scope.DeviceId.ToString()}, true),
                           pg_catalog.set_config('craftos.mobile_operation', {operation.OperationId.ToString()}, true)
                    """, ct);
                await db.LockPerson(scope.TenantId, scope.CompanyId, employee, ct);
                await authority.Recheck(ct);
                var saved = await db.Set<MobileAttendanceReceipt>().AsNoTracking().SingleOrDefaultAsync(r =>
                    r.TenantId == scope.TenantId && r.CompanyId == scope.CompanyId && r.EmployeeId == employee &&
                    r.OperationId == operation.OperationId && r.UserId == scope.UserId && r.MembershipId == scope.MembershipId &&
                    r.DeviceId == scope.DeviceId, ct);
                if (saved is not null)
                {
                    if (saved.CaptureRevision != operation.CaptureGrantRevision || saved.Digest != digest) throw Conflict();
                    await SelectRecord(ct);
                    // Defense in depth: a damaged binding must never produce
                    // a false acknowledgement, even if a database guard drifts.
                    if (saved.TimesheetId is Guid applied)
                    {
                        if (await db.MobileConflictReserved(scope.TenantId, scope.CompanyId, employee, operation.OperationId, ct) ||
                            !await db.Set<Timesheet>().AnyAsync(s => s.TenantId == scope.TenantId && s.CompanyId == scope.CompanyId &&
                                s.EmployeeId == employee && s.Id == applied && s.RequestId == operation.OperationId, ct)) throw Conflict();
                    }
                    else if (!await db.MobileConflictReserved(scope.TenantId, scope.CompanyId, employee, operation.OperationId, ct))
                        throw Conflict();
                    await authority.Recheck(ct);
                    return new OwnAttendanceDeliveryResult(View(saved), false);
                }

                await SelectRecord(ct);
                // Existing web request IDs are not mobile receipts, even if
                // their attendance content matches. No adoption or overwrite.
                if (await db.MobileConflictReserved(scope.TenantId, scope.CompanyId, employee, operation.OperationId, ct) ||
                    await db.Set<Timesheet>().AnyAsync(s => s.TenantId == scope.TenantId && s.CompanyId == scope.CompanyId &&
                        s.EmployeeId == employee && s.RequestId == operation.OperationId, ct)) throw Conflict();
                var key = new TimesheetKey(scope.TenantId, scope.CompanyId, employee, Guid.CreateVersion7());
                var shift = new RecordedShift(key, operation.Start, operation.End, operation.Intervals);
                Guid? timesheet = await db.TryAppendOwnShift(shift, operation.OperationId, ct) ? key.Id : null;
                await db.Database.ExecuteSqlRawAsync("SELECT pg_catalog.set_config('craftos.operation', 'time_tracking.mobile_receipt', true)", ct);
                if (timesheet is null)
                {
                    // The claim is committed only together with the actual
                    // conflict receipt; the reverse FK is deferred to commit.
                    db.Add(new MobileAttendanceConflictClaim(scope.TenantId, scope.CompanyId, employee, operation.OperationId));
                    await db.SaveChangesAsync(ct);
                }
                var receipt = new MobileAttendanceReceipt(scope.TenantId, scope.CompanyId, employee, operation.OperationId,
                    scope.UserId, scope.MembershipId, scope.DeviceId, operation.CaptureGrantRevision, digest, timesheet);
                db.Add(receipt);
                await db.SaveChangesAsync(ct);
                // If authorization expired while waiting or writing, rollback
                // all destination effects, including invalidations and receipt.
                await authority.Recheck(ct);
                return new OwnAttendanceDeliveryResult(View(receipt), true);
            }, ct, IsolationLevel.ReadCommitted);
    }

    private Task SelectRecord(CancellationToken ct) => db.Database.ExecuteSqlRawAsync(
        "SELECT pg_catalog.set_config('craftos.operation', 'time_tracking.record', true)", ct);

    private static OwnAttendanceReceipt View(MobileAttendanceReceipt row) => new(row.TenantId, row.CompanyId,
        row.UserId, row.MembershipId, row.DeviceId, row.OperationId, row.CaptureRevision, row.Digest,
        row.TimesheetId is null ? "conflict" : "applied", row.TimesheetId is null ? 0 : 1, row.TimesheetId);
}
