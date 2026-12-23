using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

// Metadata-only mirrors of already immutable, independently persisted source
// records. No recipient payload, time intervals, customer/project positions,
// account credentials or permission grants. These rows have INSERT-only
// source runtime access; transfer-specific reads require a separate reviewed path.
internal sealed record PeriodTransferSealPin(Guid TenantId, Guid CompanyId, Guid PeriodId,
    PeriodRecipient Recipient, Guid SeriesId, string SourceKey, int ContractVersion, string PayloadKey);
internal sealed record PeriodTransferApprovalPin(Guid TenantId, Guid CompanyId, Guid PeriodId,
    PeriodRecipient Recipient, Guid BranchId, Guid EmployeeId, Guid ApplicantId, Guid ApplicantMembershipId,
    string Month, long Version, Guid? PreviousId, string SourceKey, Guid ApprovalRequestId);
internal sealed record PeriodTransferReceiptPin(Guid TenantId, Guid CompanyId, Guid PeriodId,
    PeriodRecipient Recipient, Guid ReceiptId);

internal static class PeriodTransferMetadataModel
{
    internal static PeriodTransferSealPin Seal(PeriodProjection p) =>
        new(p.TenantId, p.CompanyId, p.PeriodId, p.Recipient, p.SeriesId, p.SourceKey,
            p.ContractVersion, p.PayloadKey);

    internal static PeriodTransferApprovalPin Approval(PeriodDelivery d, PeriodDecision a) =>
        new(d.TenantId, d.CompanyId, d.PeriodId, d.Recipient, d.BranchId, d.EmployeeId, d.ApplicantId,
            d.ApplicantMembershipId, d.Month, d.Version, d.PreviousId, d.SourceKey, a.RequestId);

    internal static PeriodTransferReceiptPin Receipt(PeriodAcknowledgement a) =>
        new(a.TenantId, a.CompanyId, a.PeriodId, a.Recipient, a.ReceiptId);

    internal static void Configure(ModelBuilder builder)
    {
        // Exact sealed/approved/received identities, not merely related message
        // IDs. Foreign keys prohibit forged hashes, approval or receipt IDs.
        builder.Entity<PeriodProjection>().HasAlternateKey(p => new
            { p.TenantId, p.CompanyId, p.PeriodId, p.Recipient, p.SeriesId, p.SourceKey, p.ContractVersion, p.PayloadKey })
            .HasName("ak_period_projection_transfer_seal");
        builder.Entity<PeriodDecision>().HasAlternateKey(d => new { d.TenantId, d.CompanyId, d.PeriodId, d.RequestId })
            .HasName("ak_period_decision_transfer_approval");
        builder.Entity<PeriodAcknowledgement>().HasAlternateKey(a =>
            new { a.TenantId, a.CompanyId, a.PeriodId, a.Recipient, a.ReceiptId }).HasName("ak_period_ack_transfer_receipt");

        builder.Entity<PeriodTransferSealPin>(row =>
        {
            row.ToTable("period_transfer_seal_pin", table =>
            {
                table.HasCheckConstraint("ck_transfer_seal_recipient", "recipient::text = ANY (ARRAY['Payroll'::text, 'Projects'::text])");
                table.HasCheckConstraint("ck_transfer_seal_digest", "source_key ~ '^[0-9A-F]{64}$' AND payload_key ~ '^[0-9A-F]{64}$' AND contract_version = 1");
            });
            row.HasKey(p => new { p.TenantId, p.CompanyId, p.PeriodId, p.Recipient }).HasName("pk_period_transfer_seal_pin");
            row.HasOne<PeriodProjection>().WithOne().HasForeignKey<PeriodTransferSealPin>(p => new
                { p.TenantId, p.CompanyId, p.PeriodId, p.Recipient, p.SeriesId, p.SourceKey, p.ContractVersion, p.PayloadKey })
                .HasPrincipalKey<PeriodProjection>(p => new
                { p.TenantId, p.CompanyId, p.PeriodId, p.Recipient, p.SeriesId, p.SourceKey, p.ContractVersion, p.PayloadKey })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_transfer_seal_projection");
            row.Property(p => p.TenantId).HasColumnName("tenant_id");
            row.Property(p => p.CompanyId).HasColumnName("company_id");
            row.Property(p => p.PeriodId).HasColumnName("period_id");
            row.Property(p => p.Recipient).HasColumnName("recipient").HasConversion<string>().HasMaxLength(8);
            row.Property(p => p.SeriesId).HasColumnName("series_id");
            row.Property(p => p.SourceKey).HasColumnName("source_key").HasMaxLength(64);
            row.Property(p => p.ContractVersion).HasColumnName("contract_version");
            row.Property(p => p.PayloadKey).HasColumnName("payload_key").HasMaxLength(64);
        });

        builder.Entity<PeriodTransferApprovalPin>(row =>
        {
            row.ToTable("period_transfer_approval_pin", table =>
            {
                table.HasCheckConstraint("ck_transfer_approval_ids",
                    "'00000000-0000-0000-0000-000000000000'::uuid <> branch_id AND '00000000-0000-0000-0000-000000000000'::uuid <> employee_id AND '00000000-0000-0000-0000-000000000000'::uuid <> applicant_id AND '00000000-0000-0000-0000-000000000000'::uuid <> applicant_membership_id AND '00000000-0000-0000-0000-000000000000'::uuid <> approval_request_id");
                table.HasCheckConstraint("ck_transfer_approval_period",
                    "month ~ '^[0-9]{4}-(0[1-9]|1[0-2])$' AND version > 0 AND " +
                    "(previous_id IS NULL OR previous_id <> period_id) AND source_key ~ '^[0-9A-F]{64}$'");
            });
            row.HasKey(p => new { p.TenantId, p.CompanyId, p.PeriodId, p.Recipient }).HasName("pk_period_transfer_approval_pin");
            row.HasOne<PeriodTransferSealPin>().WithOne().HasForeignKey<PeriodTransferApprovalPin>(p =>
                new { p.TenantId, p.CompanyId, p.PeriodId, p.Recipient })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_transfer_approval_seal");
            row.HasOne<PeriodDelivery>().WithOne().HasForeignKey<PeriodTransferApprovalPin>(p =>
                new { p.TenantId, p.CompanyId, p.PeriodId, p.Recipient })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_transfer_approval_delivery");
            row.HasOne<PeriodDecision>().WithMany().HasForeignKey(p =>
                new { p.TenantId, p.CompanyId, p.PeriodId, p.ApprovalRequestId })
                .HasPrincipalKey(p => new { p.TenantId, p.CompanyId, p.PeriodId, p.RequestId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_transfer_approval_decision");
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
            row.Property(p => p.ApprovalRequestId).HasColumnName("approval_request_id");
        });

        builder.Entity<PeriodTransferReceiptPin>(row =>
        {
            row.ToTable("period_transfer_receipt_pin", table =>
                table.HasCheckConstraint("ck_transfer_receipt_id", "receipt_id <> '00000000-0000-0000-0000-000000000000'"));
            row.HasKey(a => new { a.TenantId, a.CompanyId, a.PeriodId, a.Recipient }).HasName("pk_period_transfer_receipt_pin");
            row.HasOne<PeriodTransferApprovalPin>().WithOne().HasForeignKey<PeriodTransferReceiptPin>(a =>
                new { a.TenantId, a.CompanyId, a.PeriodId, a.Recipient })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_transfer_receipt_approval");
            row.HasOne<PeriodAcknowledgement>().WithOne().HasForeignKey<PeriodTransferReceiptPin>(a =>
                new { a.TenantId, a.CompanyId, a.PeriodId, a.Recipient, a.ReceiptId })
                .HasPrincipalKey<PeriodAcknowledgement>(a =>
                    new { a.TenantId, a.CompanyId, a.PeriodId, a.Recipient, a.ReceiptId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_transfer_receipt_ack");
            row.Property(a => a.TenantId).HasColumnName("tenant_id");
            row.Property(a => a.CompanyId).HasColumnName("company_id");
            row.Property(a => a.PeriodId).HasColumnName("period_id");
            row.Property(a => a.Recipient).HasColumnName("recipient").HasConversion<string>().HasMaxLength(8);
            row.Property(a => a.ReceiptId).HasColumnName("receipt_id");
        });
    }
}
