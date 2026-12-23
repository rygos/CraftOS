using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

// A projection is sealed with its source at submission. It cannot be read before
// an approved decision appends a matching delivery in the same transaction.
internal sealed record PeriodProjection(Guid TenantId, Guid CompanyId, Guid PeriodId, PeriodRecipient Recipient,
    Guid SeriesId, string SourceKey, int ContractVersion, string PayloadKey, string Payload);
internal sealed record PeriodDelivery(Guid TenantId, Guid CompanyId, Guid PeriodId, PeriodRecipient Recipient,
    Guid BranchId, Guid EmployeeId, Guid ApplicantId, Guid ApplicantMembershipId,
    string Month, long Version, Guid? PreviousId, string SourceKey);
internal sealed record PeriodAttempt(Guid TenantId, Guid CompanyId, Guid PeriodId, PeriodRecipient Recipient,
    Guid ClaimId, Guid ActorId, Guid MembershipId, DateTime ClaimedAt, DateTime ExpiresAt);
internal sealed record PeriodAcknowledgement(Guid TenantId, Guid CompanyId, Guid PeriodId, PeriodRecipient Recipient,
    Guid ClaimId, Guid ReceiptId, DateTime ReceivedAt, DateTime AcknowledgedAt);

internal static class PeriodDeliveryModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<PeriodProjection>(row =>
        {
            row.ToTable("period_projection", t =>
            {
                t.HasCheckConstraint("ck_projection_recipient", "recipient IN ('Payroll', 'Projects')");
                t.HasCheckConstraint("ck_projection_source", "source_key ~ '^[0-9A-F]{64}$'");
                t.HasCheckConstraint("ck_projection_contract", "contract_version = 1 AND payload_key ~ '^[0-9A-F]{64}$'");
                t.HasCheckConstraint("ck_projection_series", "series_id <> '00000000-0000-0000-0000-000000000000'");
                t.HasCheckConstraint("ck_projection_content",
                    "(recipient = 'Payroll' AND jsonb_typeof(payload) = 'object') OR " +
                    "(recipient = 'Projects' AND jsonb_typeof(payload) = 'array')");
            });
            row.HasKey(p => new { p.TenantId, p.CompanyId, p.PeriodId, p.Recipient }).HasName("pk_period_projection");
            row.HasOne<PeriodSubmission>().WithMany().HasForeignKey(p => new { p.TenantId, p.CompanyId, p.PeriodId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_projection_submission");
            row.Property(p => p.TenantId).HasColumnName("tenant_id");
            row.Property(p => p.CompanyId).HasColumnName("company_id");
            row.Property(p => p.PeriodId).HasColumnName("period_id");
            row.Property(p => p.Recipient).HasColumnName("recipient").HasConversion<string>().HasMaxLength(8);
            row.Property(p => p.SeriesId).HasColumnName("series_id");
            row.Property(p => p.SourceKey).HasColumnName("source_key").HasMaxLength(64);
            row.Property(p => p.ContractVersion).HasColumnName("contract_version");
            row.Property(p => p.PayloadKey).HasColumnName("payload_key").HasMaxLength(64);
            row.Property(p => p.Payload).HasColumnName("payload").HasColumnType("jsonb");
        });

        builder.Entity<PeriodDelivery>(row =>
        {
            row.ToTable("period_delivery");
            row.HasKey(p => new { p.TenantId, p.CompanyId, p.PeriodId, p.Recipient }).HasName("pk_period_delivery");
            row.HasOne<PeriodProjection>().WithOne().HasForeignKey<PeriodDelivery>(p =>
                new { p.TenantId, p.CompanyId, p.PeriodId, p.Recipient })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_delivery_projection");
            row.HasOne<PeriodDecision>().WithMany().HasForeignKey(p => new { p.TenantId, p.CompanyId, p.PeriodId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_delivery_decision");
            row.HasIndex(p => new { p.TenantId, p.CompanyId, p.BranchId, p.Recipient, p.PeriodId })
                .HasDatabaseName("ix_delivery_branch");
            row.HasIndex(p => new { p.TenantId, p.CompanyId, p.EmployeeId, p.Month, p.Version, p.Recipient })
                .IsUnique().HasDatabaseName("ux_delivery_version");
            row.Property(p => p.TenantId).HasColumnName("tenant_id");
            row.Property(p => p.CompanyId).HasColumnName("company_id");
            row.Property(p => p.PeriodId).HasColumnName("period_id");
            row.Property(p => p.Recipient).HasColumnName("recipient").HasConversion<string>().HasMaxLength(8);
            row.Property(p => p.BranchId).HasColumnName("branch_id");
            row.Property(p => p.EmployeeId).HasColumnName("employee_id");
            row.Property(p => p.ApplicantId).HasColumnName("applicant_id");
            row.Property(p => p.ApplicantMembershipId).HasColumnName("applicant_membership_id");
            row.Property(p => p.Month).HasColumnName("month").HasMaxLength(7);
            row.Property(p => p.Version).HasColumnName("version");
            row.Property(p => p.PreviousId).HasColumnName("previous_id");
            row.Property(p => p.SourceKey).HasColumnName("source_key").HasMaxLength(64);
        });

        builder.Entity<PeriodAttempt>(row =>
        {
            row.ToTable("period_attempt", t =>
            {
                t.HasCheckConstraint("ck_attempt_lease", "expires_at = claimed_at + interval '30 seconds'");
                t.HasCheckConstraint("ck_attempt_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN " +
                    "(claim_id, actor_id, membership_id)");
            });
            row.HasKey(a => new { a.TenantId, a.CompanyId, a.PeriodId, a.Recipient, a.ClaimId }).HasName("pk_period_attempt");
            row.HasOne<PeriodDelivery>().WithMany().HasForeignKey(a =>
                new { a.TenantId, a.CompanyId, a.PeriodId, a.Recipient })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_attempt_delivery");
            row.HasIndex(a => new { a.TenantId, a.CompanyId, a.PeriodId, a.Recipient, a.ClaimedAt })
                .IsUnique().HasDatabaseName("ux_attempt_start");
            row.Property(a => a.TenantId).HasColumnName("tenant_id");
            row.Property(a => a.CompanyId).HasColumnName("company_id");
            row.Property(a => a.PeriodId).HasColumnName("period_id");
            row.Property(a => a.Recipient).HasColumnName("recipient").HasConversion<string>().HasMaxLength(8);
            row.Property(a => a.ClaimId).HasColumnName("claim_id");
            row.Property(a => a.ActorId).HasColumnName("actor_id");
            row.Property(a => a.MembershipId).HasColumnName("membership_id");
            row.Property(a => a.ClaimedAt).HasColumnName("claimed_at");
            row.Property(a => a.ExpiresAt).HasColumnName("expires_at");
        });

        builder.Entity<PeriodAcknowledgement>(row =>
        {
            row.ToTable("period_ack", t =>
            {
                t.HasCheckConstraint("ck_ack_id", "receipt_id <> '00000000-0000-0000-0000-000000000000'");
                t.HasCheckConstraint("ck_ack_time", "acknowledged_at >= received_at");
            });
            row.HasKey(a => new { a.TenantId, a.CompanyId, a.PeriodId, a.Recipient }).HasName("pk_period_ack");
            row.HasOne<PeriodAttempt>().WithOne().HasForeignKey<PeriodAcknowledgement>(a =>
                new { a.TenantId, a.CompanyId, a.PeriodId, a.Recipient, a.ClaimId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_ack_attempt");
            row.HasIndex(a => new { a.TenantId, a.CompanyId, a.Recipient, a.ReceiptId })
                .IsUnique().HasDatabaseName("ux_ack_receipt");
            row.Property(a => a.TenantId).HasColumnName("tenant_id");
            row.Property(a => a.CompanyId).HasColumnName("company_id");
            row.Property(a => a.PeriodId).HasColumnName("period_id");
            row.Property(a => a.Recipient).HasColumnName("recipient").HasConversion<string>().HasMaxLength(8);
            row.Property(a => a.ClaimId).HasColumnName("claim_id");
            row.Property(a => a.ReceiptId).HasColumnName("receipt_id");
            row.Property(a => a.ReceivedAt).HasColumnName("received_at");
            row.Property(a => a.AcknowledgedAt).HasColumnName("acknowledged_at");
        });
    }
}
