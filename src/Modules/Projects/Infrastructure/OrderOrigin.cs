using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

internal sealed record OrderOrigin(Guid TenantId, Guid OrderId, Guid CompanyId, Guid CustomerId, Guid QuoteId,
    long Revision, Guid AcceptanceId, Guid ReleaseId, Guid VariantId, DateTime AcceptedAt, string Digest,
    string Currency, string Net, long? Sequence);

internal static class OrderOriginModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<RegisteredOrder>()
            .HasAlternateKey(row => new { row.TenantId, row.Id, row.CompanyId, row.CustomerId })
            .HasName("ak_order_party");
        builder.Entity<OrderOrigin>(row =>
        {
            row.ToTable("order_origin", checks =>
            {
                checks.HasCheckConstraint("ck_order_contract_numbers", "revision >= 1 AND sequence >= 1");
                checks.HasCheckConstraint("ck_order_contract_digest", "digest ~ '^[0-9A-F]{64}$'");
                checks.HasCheckConstraint("ck_order_contract_amount",
                    "currency IN ('EUR','CHF','GBP','USD') AND net ~ '^[0-9]+[.][0-9]{2}$'");
            });
            row.HasKey(r => new { r.TenantId, r.OrderId }).HasName("pk_order_origin");
            row.HasIndex(r => new { r.TenantId, r.AcceptanceId }).IsUnique().HasDatabaseName("ux_order_acceptance");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.QuoteId, r.Revision })
                .IsUnique().HasDatabaseName("ux_order_edition");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Sequence })
                .IsUnique().HasDatabaseName("ux_order_sequence");
            row.HasOne<RegisteredOrder>().WithOne()
                .HasForeignKey<OrderOrigin>(r => new { r.TenantId, r.OrderId, r.CompanyId, r.CustomerId })
                .HasPrincipalKey<RegisteredOrder>(r => new { r.TenantId, r.Id, r.CompanyId, r.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_order_party");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.OrderId).HasColumnName("order_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.QuoteId).HasColumnName("quote_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.AcceptanceId).HasColumnName("acceptance_id");
            row.Property(r => r.ReleaseId).HasColumnName("release_id");
            row.Property(r => r.VariantId).HasColumnName("variant_id");
            row.Property(r => r.AcceptedAt).HasColumnName("accepted_at");
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(r => r.Currency).HasColumnName("currency").HasMaxLength(3);
            row.Property(r => r.Net).HasColumnName("net").HasMaxLength(32);
            row.Property(r => r.Sequence).HasColumnName("sequence");
        });
    }
}
