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
    // Add these exact constraints only in the synchronized migration, after
    // both model tables and nonpartial unique indexes have been created.
    // EF alternate keys would mark the historical nullable request_id as
    // required, so the two composite bindings are explicit PostgreSQL DDL.
    internal const string BindingConstraintsSql = """
        ALTER TABLE time_tracking.mobile_attendance_receipt
            ADD CONSTRAINT fk_mobile_attendance_timesheet_request
            FOREIGN KEY (tenant_id, company_id, employee_id, timesheet_id, operation_id)
            REFERENCES time_tracking.timesheet (tenant_id, company_id, employee_id, id, request_id)
            ON DELETE RESTRICT;
        ALTER TABLE time_tracking.mobile_attendance_conflict_claim
            ADD CONSTRAINT fk_mobile_attendance_claim_receipt
            FOREIGN KEY (tenant_id, company_id, employee_id, operation_id)
            REFERENCES time_tracking.mobile_attendance_receipt (tenant_id, company_id, employee_id, conflict_operation_id)
            ON DELETE NO ACTION DEFERRABLE INITIALLY DEFERRED;
        """;

    // Migration draft: claims expose no receipt fields; each access is
    // restricted to one exact operation in the current personal scope.
    // Copy the reviewed literal into an immutable synchronized migration and
    // add exact readiness checks there, never reference this mutable draft.
    internal const string ScopePolicySql = """
        REVOKE ALL ON time_tracking.mobile_attendance_conflict_claim FROM PUBLIC;
        ALTER TABLE time_tracking.mobile_attendance_conflict_claim ENABLE ROW LEVEL SECURITY;
        ALTER TABLE time_tracking.mobile_attendance_conflict_claim FORCE ROW LEVEL SECURITY;
        CREATE POLICY read_mobile_attendance_claim ON time_tracking.mobile_attendance_conflict_claim FOR SELECT TO craftos_host_runtime
            USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
               AND operation_id = nullif(current_setting('craftos.mobile_operation', true), '')::uuid
               AND current_setting('craftos.operation', true) IN ('time_tracking.record', 'time_tracking.mobile_receipt'));
        CREATE POLICY append_mobile_attendance_claim ON time_tracking.mobile_attendance_conflict_claim FOR INSERT TO craftos_host_runtime
            WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
               AND operation_id = nullif(current_setting('craftos.mobile_operation', true), '')::uuid
               AND current_setting('craftos.operation', true) = 'time_tracking.mobile_receipt');
        GRANT SELECT (tenant_id, company_id, employee_id, operation_id),
              INSERT (tenant_id, company_id, employee_id, operation_id)
              ON time_tracking.mobile_attendance_conflict_claim TO craftos_host_runtime;

        REVOKE ALL ON time_tracking.mobile_attendance_receipt FROM PUBLIC;
        ALTER TABLE time_tracking.mobile_attendance_receipt ENABLE ROW LEVEL SECURITY;
        ALTER TABLE time_tracking.mobile_attendance_receipt FORCE ROW LEVEL SECURITY;
        CREATE POLICY read_mobile_attendance_receipt ON time_tracking.mobile_attendance_receipt FOR SELECT TO craftos_host_runtime
            USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
               AND operation_id = nullif(current_setting('craftos.mobile_operation', true), '')::uuid
               AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
               AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
               AND device_id = nullif(current_setting('craftos.mobile_device', true), '')::uuid
               AND current_setting('craftos.operation', true) = 'time_tracking.mobile_receipt');
        CREATE POLICY append_mobile_attendance_receipt ON time_tracking.mobile_attendance_receipt FOR INSERT TO craftos_host_runtime
            WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
               AND operation_id = nullif(current_setting('craftos.mobile_operation', true), '')::uuid
               AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
               AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
               AND device_id = nullif(current_setting('craftos.mobile_device', true), '')::uuid
               AND current_setting('craftos.operation', true) = 'time_tracking.mobile_receipt');
        GRANT SELECT (tenant_id, company_id, employee_id, operation_id, user_id, membership_id,
                      device_id, capture_revision, digest, timesheet_id, conflict_operation_id),
              INSERT (tenant_id, company_id, employee_id, operation_id, user_id, membership_id,
                      device_id, capture_revision, digest, timesheet_id)
              ON time_tracking.mobile_attendance_receipt TO craftos_host_runtime;
        """;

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
