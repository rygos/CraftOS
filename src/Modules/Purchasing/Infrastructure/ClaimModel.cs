using Microsoft.EntityFrameworkCore;

namespace CraftOS.Purchasing.Infrastructure;

internal sealed record SupplierClaim(Guid TenantId, Guid CompanyId, Guid Id, Guid RequestId, Guid SupplierId,
    Guid ReceiptId, Guid PostingId, decimal Quantity, string Reason, Guid ActorId, DateTime OccurredAt);

internal sealed record ClaimStep(Guid TenantId, Guid CompanyId, Guid ClaimId, long Revision, Guid RequestId,
    Guid SupplierId, string Action, string Reason, string? Reference, string? Net, Guid ActorId, DateTime OccurredAt);

public sealed partial class PurchasingDbContext
{
    private static void ConfigureClaims(ModelBuilder builder)
    {
        builder.Entity<SupplierClaim>(row =>
        {
            Supplied(row, "supplier_claim");
            row.ToTable("supplier_claim", t => t.HasCheckConstraint("ck_supplier_claim",
                "quantity > 0 AND length(reason) > 0"));
            row.Property(r => r.PostingId).HasColumnName("posting_id");
            row.Property(r => r.ReceiptId).HasColumnName("receipt_id");
            row.Property(r => r.Quantity).HasColumnName("quantity").HasPrecision(15, 6);
            row.Property(r => r.Reason).HasColumnName("reason").HasMaxLength(300);
            row.HasOne<GoodsReceipt>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.ReceiptId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_supplier_claim_receipt");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.PostingId })
                .IsUnique().HasDatabaseName("ux_supplier_claim_posting");
        });
        builder.Entity<ClaimStep>(row =>
        {
            Scoped(row);
            row.ToTable("claim_step", t => t.HasCheckConstraint("ck_claim_step", """
                revision > 0 AND length(reason) > 0 AND (
                    (action = 'credit' AND reference IS NOT NULL AND net IS NOT NULL) OR
                    (action = 'dispatch' AND reference IS NOT NULL AND net IS NULL) OR
                    (action IN ('cancel','approve','decline') AND reference IS NULL AND net IS NULL))
                """));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.ClaimId, r.Revision }).HasName("pk_claim_step");
            row.Property(r => r.ClaimId).HasColumnName("claim_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.SupplierId).HasColumnName("supplier_id");
            row.Property(r => r.Action).HasColumnName("action").HasMaxLength(16);
            row.Property(r => r.Reason).HasColumnName("reason").HasMaxLength(300);
            row.Property(r => r.Reference).HasColumnName("reference").HasMaxLength(64);
            row.Property(r => r.Net).HasColumnName("net").HasMaxLength(16);
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.RequestId })
                .IsUnique().HasDatabaseName("ux_claim_step_request");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.SupplierId, r.Reference })
                .HasFilter("action = 'credit'").HasDatabaseName("ix_claim_step_credit");
            row.HasOne<SupplierClaim>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.ClaimId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_claim_step_claim");
        });
    }
}
