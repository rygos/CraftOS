using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

// Only the scoped reference can be read back by the host. The actor, request, timestamp
// and complete canonical evidence remain append-only and never enter an API projection.
internal sealed record WarningAcknowledgement(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid TimesheetId,
    string BasisKey, string Basis, Guid BranchId, Guid SubjectUserId, Guid SubjectMembershipId,
    Guid ReviewerId, Guid ActorId, Guid MembershipId, Guid RequestId, DateOnly ReportDay, DateTime AcknowledgedAt);

public sealed partial class TimeTrackingDbContext
{
    internal IQueryable<WarningAcknowledgement> Acknowledgements(Guid tenant, Guid company, Guid employee) =>
        Set<WarningAcknowledgement>().AsNoTracking().Where(w =>
            w.TenantId == tenant && w.CompanyId == company && w.EmployeeId == employee);

    private static void ConfigureWarnings(ModelBuilder builder)
    {
        builder.Entity<WarningAcknowledgement>(row =>
        {
            row.ToTable("warning_acknowledgement", table =>
            {
                table.HasCheckConstraint("ck_warning_ids",
                    "'00000000-0000-0000-0000-000000000000'::uuid NOT IN " +
                    "(branch_id, subject_user_id, subject_membership_id, reviewer_id, actor_id, membership_id, request_id)");
                table.HasCheckConstraint("ck_warning_peer",
                    "employee_id <> reviewer_id AND subject_user_id <> actor_id AND subject_membership_id <> membership_id");
                table.HasCheckConstraint("ck_warning_basis",
                    "basis_key ~ '^[A-F0-9]{64}$' AND jsonb_typeof(basis) = 'object' AND " +
                    "basis ?& ARRAY['Format','Kind','StartTicks','EndTicks','ActualTicks','LimitTicks','Current','Models']");
            });
            row.HasKey(w => new { w.TenantId, w.CompanyId, w.EmployeeId, w.BasisKey }).HasName("pk_warning_ack");
            row.HasOne<Timesheet>().WithMany().HasForeignKey(w =>
                new { w.TenantId, w.CompanyId, w.EmployeeId, w.TimesheetId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_warning_sheet");
            row.HasIndex(w => new { w.TenantId, w.CompanyId, w.ActorId, w.RequestId })
                .IsUnique().HasDatabaseName("ux_warning_request");
            row.Property(w => w.TenantId).HasColumnName("tenant_id");
            row.Property(w => w.CompanyId).HasColumnName("company_id");
            row.Property(w => w.EmployeeId).HasColumnName("employee_id");
            row.Property(w => w.TimesheetId).HasColumnName("timesheet_id");
            row.Property(w => w.BasisKey).HasColumnName("basis_key").HasMaxLength(64);
            row.Property(w => w.Basis).HasColumnName("basis").HasColumnType("jsonb");
            row.Property(w => w.BranchId).HasColumnName("branch_id");
            row.Property(w => w.SubjectUserId).HasColumnName("subject_user_id");
            row.Property(w => w.SubjectMembershipId).HasColumnName("subject_membership_id");
            row.Property(w => w.ReviewerId).HasColumnName("reviewer_id");
            row.Property(w => w.ActorId).HasColumnName("actor_id");
            row.Property(w => w.MembershipId).HasColumnName("membership_id");
            row.Property(w => w.RequestId).HasColumnName("request_id");
            row.Property(w => w.ReportDay).HasColumnName("report_day");
            row.Property(w => w.AcknowledgedAt).HasColumnName("acknowledged_at");
        });
    }
}
