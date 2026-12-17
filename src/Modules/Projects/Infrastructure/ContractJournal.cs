using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

internal sealed record ContractEntry(Guid TenantId, Guid OrderId, Guid CompanyId, Guid CustomerId, long Revision,
    Guid EntryId, string Kind, Guid ActorId, DateTime OccurredAt, Guid? GrantId, Guid? RecipientId, string Content);

internal sealed record OrderDeed(Guid TenantId, Guid OrderId, Guid CompanyId, Guid CustomerId,
    Guid GuaranteeId, Guid ActorId, string CertificateKey, string Content, string Digest);

internal static class ContractJournal
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<ContractEntry>(row =>
        {
            row.ToTable("contract_entry", t =>
            {
                t.HasCheckConstraint("ck_contract_item", "revision > 0 AND length(content) > 2 AND " +
                    "kind IN ('base','draft','send','withdraw','decision','hold','guarantee','release','payout','receipt','return')");
                t.HasCheckConstraint("ck_contract_recipient", "(grant_id IS NULL) = (recipient_id IS NULL) AND " +
                    "(kind NOT IN ('send','decision') OR grant_id IS NOT NULL) AND " +
                    "(kind IN ('send','withdraw','decision') OR grant_id IS NULL) AND " +
                    "(kind <> 'decision' OR actor_id = recipient_id) AND " +
                    "(kind <> 'send' OR actor_id <> recipient_id)");
            });
            row.HasKey(r => new { r.TenantId, r.OrderId, r.Revision }).HasName("pk_contract_entry");
            row.HasIndex(r => new { r.TenantId, r.GrantId, r.RecipientId, r.Revision }).HasFilter("grant_id IS NOT NULL")
                .HasDatabaseName("ix_contract_notice");
            row.HasOne<RegisteredOrder>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.OrderId, r.CompanyId, r.CustomerId })
                .HasPrincipalKey(r => new { r.TenantId, r.Id, r.CompanyId, r.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_contract_order");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.OrderId).HasColumnName("order_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.EntryId).HasColumnName("entry_id");
            row.Property(r => r.Kind).HasColumnName("kind").HasMaxLength(16);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
            row.Property(r => r.GrantId).HasColumnName("grant_id");
            row.Property(r => r.RecipientId).HasColumnName("recipient_id");
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(8388608);
        });
        builder.Entity<OrderDeed>(row =>
        {
            row.ToTable("order_deed", t => t.HasCheckConstraint("ck_order_deed",
                "certificate_key ~ '^[0-9A-F]{64}$' AND digest ~ '^[0-9A-F]{64}$' AND length(content) > 2"));
            row.HasKey(r => new { r.TenantId, r.OrderId, r.GuaranteeId }).HasName("pk_order_deed");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.CertificateKey }).IsUnique()
                .HasDatabaseName("ux_company_guarantee_certificate");
            row.HasOne<ContractEntry>().WithOne()
                .HasForeignKey<OrderDeed>(r => new { r.TenantId, r.OrderId, r.CompanyId, r.CustomerId, r.GuaranteeId })
                .HasPrincipalKey<ContractEntry>(r => new { r.TenantId, r.OrderId, r.CompanyId, r.CustomerId, r.EntryId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_deed_guarantee");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.OrderId).HasColumnName("order_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.GuaranteeId).HasColumnName("guarantee_id");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.CertificateKey).HasColumnName("certificate_key").HasMaxLength(64);
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(131072);
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
        });
    }
}
