using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

// The original typed digest, not a second copy of the attendance payload.
// A conflict has no timesheet and remains terminal under its operation ID.
internal sealed record MobileAttendanceReceipt(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid OperationId,
    Guid UserId, Guid MembershipId, Guid DeviceId, long CaptureRevision, string Digest, Guid? TimesheetId)
{
    // Database-generated: only a terminal conflict has a reservation.
    public Guid? ConflictOperationId { get; private set; }
}

// Only a four-column reservation, no receipt payload, user/device identity,
// digest, timesheet or result data. The legacy own-time writer needs only
// existence within the current person after acquiring the person lock.
internal sealed record MobileAttendanceConflictClaim(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid OperationId);

internal static class MobileAttendanceModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<Timesheet>().HasIndex(s => new { s.TenantId, s.CompanyId, s.EmployeeId, s.Id, s.RequestId })
            .IsUnique().HasDatabaseName("uq_mobile_attendance_timesheet_request");
        builder.Entity<MobileAttendanceConflictClaim>(row =>
        {
            row.ToTable("mobile_attendance_conflict_claim", t =>
                t.HasCheckConstraint("ck_mobile_attendance_claim_key", "tenant_id <> '00000000-0000-0000-0000-000000000000' AND " +
                    "company_id <> '00000000-0000-0000-0000-000000000000' AND employee_id <> '00000000-0000-0000-0000-000000000000' AND " +
                    "operation_id <> '00000000-0000-0000-0000-000000000000'"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId, r.OperationId }).HasName("pk_mobile_attendance_conflict_claim");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.EmployeeId).HasColumnName("employee_id");
            row.Property(r => r.OperationId).HasColumnName("operation_id");
        });
        builder.Entity<MobileAttendanceReceipt>(row =>
        {
            row.ToTable("mobile_attendance_receipt", t =>
            {
                t.HasCheckConstraint("ck_mobile_attendance_capture", "capture_revision > 0");
                t.HasCheckConstraint("ck_mobile_attendance_digest", "digest ~ '^[0-9A-F]{64}$'");
                t.HasCheckConstraint("ck_mobile_attendance_key", "tenant_id <> '00000000-0000-0000-0000-000000000000' AND " +
                    "company_id <> '00000000-0000-0000-0000-000000000000' AND employee_id <> '00000000-0000-0000-0000-000000000000' AND " +
                    "operation_id <> '00000000-0000-0000-0000-000000000000' AND user_id <> '00000000-0000-0000-0000-000000000000' AND " +
                    "membership_id <> '00000000-0000-0000-0000-000000000000' AND device_id <> '00000000-0000-0000-0000-000000000000'");
            });
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId, r.OperationId }).HasName("pk_mobile_attendance_receipt");
            row.HasOne<Timesheet>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId, r.TimesheetId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_mobile_attendance_timesheet");
            row.HasOne<MobileAttendanceConflictClaim>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId, r.ConflictOperationId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_mobile_attendance_receipt_claim");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.EmployeeId, r.ConflictOperationId }).IsUnique()
                .HasDatabaseName("uq_mobile_attendance_conflict_operation");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.EmployeeId, r.TimesheetId }).IsUnique()
                .HasFilter("timesheet_id IS NOT NULL").HasDatabaseName("uq_mobile_attendance_timesheet");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.EmployeeId).HasColumnName("employee_id");
            row.Property(r => r.OperationId).HasColumnName("operation_id");
            row.Property(r => r.UserId).HasColumnName("user_id");
            row.Property(r => r.MembershipId).HasColumnName("membership_id");
            row.Property(r => r.DeviceId).HasColumnName("device_id");
            row.Property(r => r.CaptureRevision).HasColumnName("capture_revision");
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(r => r.TimesheetId).HasColumnName("timesheet_id");
            row.Property(r => r.ConflictOperationId).HasColumnName("conflict_operation_id")
                .HasComputedColumnSql("CASE WHEN timesheet_id IS NULL THEN operation_id ELSE NULL END", stored: true);
        });
    }
}
