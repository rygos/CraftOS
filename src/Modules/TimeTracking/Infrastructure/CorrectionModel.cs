using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

internal sealed record Correction(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid TimesheetId, Guid Id,
    Guid BranchId, Guid ActorId, Guid MembershipId, Guid RequestId, DateTime RequestedAt,
    long Sequence, long BaseVersion, long WorkStartUtcTicks, long PreviousEndUtcTicks, long ProposedEndUtcTicks,
    long ShiftEndUtcTicks, string Reason);

// Append one invalidation on a conflicting recording or a later allocation.
// No project reference, staff data or automated decision is stored here.
internal sealed record CorrectionConflict(Guid TenantId, Guid CompanyId, Guid CorrectionId);

// Separate terminal event. Withdrawal never participates in effective time or approval counts.
internal sealed record CorrectionWithdrawal(Guid TenantId, Guid CompanyId, Guid CorrectionId, Guid ActorId,
    Guid RequestId, DateTime WithdrawnAt);

internal sealed record CorrectionDecision(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid TimesheetId,
    Guid CorrectionId, Guid BranchId, long BaseVersion, Guid ReviewerId, Guid ActorId, Guid MembershipId,
    Guid RequestId, DateTime DecidedAt, bool Approved);

public sealed partial class TimeTrackingDbContext
{
    private static void ConfigureCorrections(ModelBuilder builder)
    {
        builder.Entity<Correction>(row =>
        {
            row.ToTable("correction", t =>
            {
                t.HasCheckConstraint("ck_correction_ids",
                    "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (id, branch_id, actor_id, membership_id, request_id)");
                t.HasCheckConstraint("ck_correction_bounds",
                    "0 <= work_start_utc_ticks AND work_start_utc_ticks < previous_end_utc_ticks AND " +
                    "previous_end_utc_ticks <= 3155378975999999999 AND previous_end_utc_ticks <> proposed_end_utc_ticks AND " +
                    "work_start_utc_ticks < proposed_end_utc_ticks AND proposed_end_utc_ticks <= shift_end_utc_ticks AND " +
                    "shift_end_utc_ticks <= 3155378975999999999");
                t.HasCheckConstraint("ck_correction_version", "sequence > base_version AND base_version >= 0");
                t.HasCheckConstraint("ck_correction_reason", "length(btrim(reason)) > 0 AND reason !~ '[[:cntrl:]]'");
            });
            row.HasKey(c => new { c.TenantId, c.CompanyId, c.Id }).HasName("pk_correction");
            row.HasOne<Timesheet>().WithMany().HasForeignKey(c =>
                new { c.TenantId, c.CompanyId, c.EmployeeId, c.TimesheetId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_correction_timesheet");
            row.HasIndex(c => new { c.TenantId, c.CompanyId, c.EmployeeId, c.RequestId })
                .IsUnique().HasDatabaseName("ux_correction_request");
            row.HasIndex(c => new { c.TenantId, c.CompanyId, c.EmployeeId, c.TimesheetId, c.Sequence })
                .IsUnique().HasDatabaseName("ux_correction_sequence");
            row.HasIndex(c => new { c.TenantId, c.CompanyId, c.BranchId, c.Id })
                .HasDatabaseName("ix_correction_branch");
            row.Property(c => c.TenantId).HasColumnName("tenant_id");
            row.Property(c => c.CompanyId).HasColumnName("company_id");
            row.Property(c => c.EmployeeId).HasColumnName("employee_id");
            row.Property(c => c.TimesheetId).HasColumnName("timesheet_id");
            row.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
            row.Property(c => c.BranchId).HasColumnName("branch_id");
            row.Property(c => c.ActorId).HasColumnName("actor_id");
            row.Property(c => c.MembershipId).HasColumnName("membership_id");
            row.Property(c => c.RequestId).HasColumnName("request_id");
            row.Property(c => c.RequestedAt).HasColumnName("requested_at");
            row.Property(c => c.Sequence).HasColumnName("sequence");
            row.Property(c => c.BaseVersion).HasColumnName("base_version");
            row.Property(c => c.WorkStartUtcTicks).HasColumnName("work_start_utc_ticks");
            row.Property(c => c.PreviousEndUtcTicks).HasColumnName("previous_end_utc_ticks");
            row.Property(c => c.ProposedEndUtcTicks).HasColumnName("proposed_end_utc_ticks");
            row.Property(c => c.ShiftEndUtcTicks).HasColumnName("shift_end_utc_ticks");
            row.Property(c => c.Reason).HasColumnName("reason").HasMaxLength(240);
        });
        builder.Entity<CorrectionConflict>(row =>
        {
            row.ToTable("correction_conflict");
            row.HasKey(c => new { c.TenantId, c.CompanyId, c.CorrectionId }).HasName("pk_correction_conflict");
            row.HasOne<Correction>().WithOne().HasForeignKey<CorrectionConflict>(c =>
                new { c.TenantId, c.CompanyId, c.CorrectionId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_conflict_correction");
            row.Property(c => c.TenantId).HasColumnName("tenant_id");
            row.Property(c => c.CompanyId).HasColumnName("company_id");
            row.Property(c => c.CorrectionId).HasColumnName("correction_id");
        });
        builder.Entity<CorrectionWithdrawal>(row =>
        {
            row.ToTable("correction_withdrawal", t => t.HasCheckConstraint("ck_correction_withdrawal_ids",
                "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (actor_id, request_id)"));
            row.HasKey(w => new { w.TenantId, w.CompanyId, w.CorrectionId }).HasName("pk_correction_withdrawal");
            row.HasOne<Correction>().WithOne().HasForeignKey<CorrectionWithdrawal>(w =>
                new { w.TenantId, w.CompanyId, w.CorrectionId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_withdrawal_correction");
            row.HasIndex(w => new { w.TenantId, w.CompanyId, w.ActorId, w.RequestId })
                .IsUnique().HasDatabaseName("ux_correction_withdrawal_request");
            row.Property(w => w.TenantId).HasColumnName("tenant_id");
            row.Property(w => w.CompanyId).HasColumnName("company_id");
            row.Property(w => w.CorrectionId).HasColumnName("correction_id");
            row.Property(w => w.ActorId).HasColumnName("actor_id");
            row.Property(w => w.RequestId).HasColumnName("request_id");
            row.Property(w => w.WithdrawnAt).HasColumnName("withdrawn_at");
        });
        builder.Entity<CorrectionDecision>(row =>
        {
            row.ToTable("correction_decision", t =>
            {
                t.HasCheckConstraint("ck_decision_reviewer", "reviewer_id <> employee_id AND base_version >= 0");
                t.HasCheckConstraint("ck_decision_ids",
                    "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (reviewer_id, actor_id, membership_id, request_id)");
            });
            row.HasKey(d => new { d.TenantId, d.CompanyId, d.CorrectionId }).HasName("pk_correction_decision");
            row.HasOne<Correction>().WithOne().HasForeignKey<CorrectionDecision>(d =>
                new { d.TenantId, d.CompanyId, d.CorrectionId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_decision_correction");
            row.HasIndex(d => new { d.TenantId, d.CompanyId, d.ActorId, d.RequestId })
                .IsUnique().HasDatabaseName("ux_decision_request");
            row.HasIndex(d => new { d.TenantId, d.CompanyId, d.EmployeeId, d.TimesheetId, d.BaseVersion })
                .IsUnique().HasFilter("approved").HasDatabaseName("ux_decision_approved_version");
            row.Property(d => d.TenantId).HasColumnName("tenant_id");
            row.Property(d => d.CompanyId).HasColumnName("company_id");
            row.Property(d => d.EmployeeId).HasColumnName("employee_id");
            row.Property(d => d.TimesheetId).HasColumnName("timesheet_id");
            row.Property(d => d.CorrectionId).HasColumnName("correction_id");
            row.Property(d => d.BranchId).HasColumnName("branch_id");
            row.Property(d => d.BaseVersion).HasColumnName("base_version");
            row.Property(d => d.ReviewerId).HasColumnName("reviewer_id");
            row.Property(d => d.ActorId).HasColumnName("actor_id");
            row.Property(d => d.MembershipId).HasColumnName("membership_id");
            row.Property(d => d.RequestId).HasColumnName("request_id");
            row.Property(d => d.DecidedAt).HasColumnName("decided_at");
            row.Property(d => d.Approved).HasColumnName("approved");
        });
    }
}
