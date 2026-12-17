using Microsoft.EntityFrameworkCore;

namespace CraftOS.Sales.Infrastructure;

internal sealed record QuoteRecord(Guid TenantId, Guid CompanyId, Guid Id, long Revision, Guid CustomerId,
    string Title, DateOnly Issued, DateOnly ValidUntil, string Currency, Guid ActorId, Guid RequestId,
    string Digest, string Content, DateTime OccurredAt);

internal static class QuoteModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<QuoteRecord>(row =>
        {
            row.ToTable("quote_revision", checks =>
            {
                checks.HasCheckConstraint("ck_quote_revision", "revision >= 1");
                checks.HasCheckConstraint("ck_quote_dates", "valid_until >= issued");
                checks.HasCheckConstraint("ck_quote_title", "length(btrim(title)) > 0 AND currency ~ '^[A-Z]{3}$'");
                checks.HasCheckConstraint("ck_quote_digest", "digest ~ '^[0-9A-F]{64}$'");
                checks.HasCheckConstraint("ck_quote_content", "length(content) BETWEEN 2 AND 2097152");
            });
            row.HasKey(q => new { q.TenantId, q.CompanyId, q.Id, q.Revision }).HasName("pk_quote_revision");
            row.HasIndex(q => new { q.TenantId, q.CompanyId, q.ActorId, q.RequestId }).IsUnique()
                .HasDatabaseName("ux_quote_request");
            row.Property(q => q.TenantId).HasColumnName("tenant_id");
            row.Property(q => q.CompanyId).HasColumnName("company_id");
            row.Property(q => q.Id).HasColumnName("id");
            row.Property(q => q.Revision).HasColumnName("revision");
            row.Property(q => q.CustomerId).HasColumnName("customer_id");
            row.Property(q => q.Title).HasColumnName("title").HasMaxLength(140);
            row.Property(q => q.Issued).HasColumnName("issued");
            row.Property(q => q.ValidUntil).HasColumnName("valid_until");
            row.Property(q => q.Currency).HasColumnName("currency").HasMaxLength(3);
            row.Property(q => q.ActorId).HasColumnName("actor_id");
            row.Property(q => q.RequestId).HasColumnName("request_id");
            row.Property(q => q.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(q => q.Content).HasColumnName("content");
            row.Property(q => q.OccurredAt).HasColumnName("occurred_at");
        });
    }
}
