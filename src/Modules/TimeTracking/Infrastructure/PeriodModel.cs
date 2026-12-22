using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

internal sealed record PeriodSubmission(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid Id, Guid BranchId,
    Guid ActorId, Guid MembershipId, Guid RequestId, DateTime SubmittedAt, string Month, long StartUtcTicks,
    long EndUtcTicks, long Version, Guid? PreviousId, string Preview, string SourceKey, string Report);

// The host may insert the complete source document but cannot read it back through either view.
internal sealed record PeriodSource(Guid TenantId, Guid CompanyId, Guid PeriodId, string Sources);
internal sealed record PeriodConflict(Guid TenantId, Guid CompanyId, Guid PeriodId);

// A withdrawal closes only the applicant's request. It is never a review decision.
internal sealed record PeriodWithdrawal(Guid TenantId, Guid CompanyId, Guid PeriodId, Guid ActorId,
    Guid RequestId, DateTime WithdrawnAt);

internal sealed record PeriodDecision(Guid TenantId, Guid CompanyId, Guid PeriodId, Guid ReviewerId,
    Guid ActorId, Guid MembershipId, Guid RequestId, DateTime DecidedAt, bool Approved);

public sealed partial class TimeTrackingDbContext
{
    private static void ConfigurePeriods(ModelBuilder builder)
    {
        builder.Entity<PeriodSubmission>(row =>
        {
            row.ToTable("period_submission", table =>
            {
                table.HasCheckConstraint("ck_period_ids",
                    "'00000000-0000-0000-0000-000000000000'::uuid NOT IN " +
                    "(tenant_id, company_id, employee_id, id, branch_id, actor_id, membership_id, request_id)");
                table.HasCheckConstraint("ck_period_bounds", Bounds);
                table.HasCheckConstraint("ck_period_version", "version > 0 AND (previous_id IS NULL OR previous_id <> id)");
                table.HasCheckConstraint("ck_period_month", "month ~ '^[0-9]{4}-(0[1-9]|1[0-2])$'");
            });
            row.HasKey(p => new { p.TenantId, p.CompanyId, p.Id }).HasName("pk_period_submission");
            row.HasOne<PeriodSubmission>().WithMany().HasForeignKey(p => new { p.TenantId, p.CompanyId, p.PreviousId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_period_previous");
            row.HasIndex(p => new { p.TenantId, p.CompanyId, p.EmployeeId, p.Month, p.Version })
                .IsUnique().HasDatabaseName("ux_period_version");
            row.HasIndex(p => new { p.TenantId, p.CompanyId, p.ActorId, p.RequestId })
                .IsUnique().HasDatabaseName("ux_period_request");
            row.HasIndex(p => new { p.TenantId, p.CompanyId, p.BranchId, p.Id }).HasDatabaseName("ix_period_branch");
            row.Property(p => p.TenantId).HasColumnName("tenant_id");
            row.Property(p => p.CompanyId).HasColumnName("company_id");
            row.Property(p => p.EmployeeId).HasColumnName("employee_id");
            row.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
            row.Property(p => p.BranchId).HasColumnName("branch_id");
            row.Property(p => p.ActorId).HasColumnName("actor_id");
            row.Property(p => p.MembershipId).HasColumnName("membership_id");
            row.Property(p => p.RequestId).HasColumnName("request_id");
            row.Property(p => p.SubmittedAt).HasColumnName("submitted_at");
            row.Property(p => p.Month).HasColumnName("month").HasMaxLength(7);
            row.Property(p => p.StartUtcTicks).HasColumnName("start_utc_ticks");
            row.Property(p => p.EndUtcTicks).HasColumnName("end_utc_ticks");
            row.Property(p => p.Version).HasColumnName("version");
            row.Property(p => p.PreviousId).HasColumnName("previous_id");
            row.Property(p => p.Preview).HasColumnName("preview").HasMaxLength(64);
            row.Property(p => p.SourceKey).HasColumnName("source_key").HasMaxLength(64);
            row.Property(p => p.Report).HasColumnName("report").HasColumnType("jsonb");
        });
        builder.Entity<PeriodSource>(row =>
        {
            row.ToTable("period_source");
            row.HasKey(s => new { s.TenantId, s.CompanyId, s.PeriodId }).HasName("pk_period_source");
            row.HasOne<PeriodSubmission>().WithOne().HasForeignKey<PeriodSource>(s =>
                new { s.TenantId, s.CompanyId, s.PeriodId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_period_source");
            row.Property(s => s.TenantId).HasColumnName("tenant_id");
            row.Property(s => s.CompanyId).HasColumnName("company_id");
            row.Property(s => s.PeriodId).HasColumnName("period_id");
            row.Property(s => s.Sources).HasColumnName("sources").HasColumnType("jsonb");
        });
        builder.Entity<PeriodConflict>(row =>
        {
            row.ToTable("period_conflict");
            row.HasKey(f => new { f.TenantId, f.CompanyId, f.PeriodId }).HasName("pk_period_conflict");
            row.HasOne<PeriodSubmission>().WithOne().HasForeignKey<PeriodConflict>(f =>
                new { f.TenantId, f.CompanyId, f.PeriodId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_period_conflict");
            row.Property(f => f.TenantId).HasColumnName("tenant_id");
            row.Property(f => f.CompanyId).HasColumnName("company_id");
            row.Property(f => f.PeriodId).HasColumnName("period_id");
        });
        builder.Entity<PeriodWithdrawal>(row =>
        {
            row.ToTable("period_withdrawal", table => table.HasCheckConstraint("ck_period_withdrawal_ids",
                "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (actor_id, request_id)"));
            row.HasKey(w => new { w.TenantId, w.CompanyId, w.PeriodId }).HasName("pk_period_withdrawal");
            row.HasOne<PeriodSubmission>().WithOne().HasForeignKey<PeriodWithdrawal>(w =>
                new { w.TenantId, w.CompanyId, w.PeriodId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_period_withdrawal");
            row.HasIndex(w => new { w.TenantId, w.CompanyId, w.ActorId, w.RequestId })
                .IsUnique().HasDatabaseName("ux_period_withdrawal_request");
            row.Property(w => w.TenantId).HasColumnName("tenant_id");
            row.Property(w => w.CompanyId).HasColumnName("company_id");
            row.Property(w => w.PeriodId).HasColumnName("period_id");
            row.Property(w => w.ActorId).HasColumnName("actor_id");
            row.Property(w => w.RequestId).HasColumnName("request_id");
            row.Property(w => w.WithdrawnAt).HasColumnName("withdrawn_at");
        });
        builder.Entity<PeriodDecision>(row =>
        {
            row.ToTable("period_decision", table =>
                table.HasCheckConstraint("ck_period_decision_ids",
                    "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (reviewer_id, actor_id, membership_id, request_id)"));
            row.HasKey(d => new { d.TenantId, d.CompanyId, d.PeriodId }).HasName("pk_period_decision");
            row.HasOne<PeriodSubmission>().WithOne().HasForeignKey<PeriodDecision>(d =>
                new { d.TenantId, d.CompanyId, d.PeriodId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_period_decision");
            row.HasIndex(d => new { d.TenantId, d.CompanyId, d.ActorId, d.RequestId })
                .IsUnique().HasDatabaseName("ux_period_decision_request");
            row.Property(d => d.TenantId).HasColumnName("tenant_id");
            row.Property(d => d.CompanyId).HasColumnName("company_id");
            row.Property(d => d.PeriodId).HasColumnName("period_id");
            row.Property(d => d.ReviewerId).HasColumnName("reviewer_id");
            row.Property(d => d.ActorId).HasColumnName("actor_id");
            row.Property(d => d.MembershipId).HasColumnName("membership_id");
            row.Property(d => d.RequestId).HasColumnName("request_id");
            row.Property(d => d.DecidedAt).HasColumnName("decided_at");
            row.Property(d => d.Approved).HasColumnName("approved");
        });
    }
}
