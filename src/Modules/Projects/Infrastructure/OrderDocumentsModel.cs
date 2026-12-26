using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

internal sealed record SavedLetter(Guid TenantId, Guid OrderId, Guid CompanyId, Guid CustomerId,
    Guid ActorId, DateTime OccurredAt, string Content, string Digest);

internal static class OrderDocumentsModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<OrderSeries>(row =>
        {
            row.ToTable("order_series", rules =>
            {
                rules.HasCheckConstraint("ck_series_counter", "revision >= 1 AND digits BETWEEN 1 AND 12 AND " +
                    "(first BETWEEN 1 AND 999999999999 OR (mode = 'manual' AND first = 1000000000000))");
                rules.HasCheckConstraint("ck_series_mode", "mode IN ('legacy', 'automatic', 'manual')");
                rules.HasCheckConstraint("ck_series_reason", "length(btrim(reason)) > 0");
            });
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Revision }).HasName("pk_order_series");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Pattern).HasColumnName("pattern").HasMaxLength(40);
            row.Property(r => r.Mode).HasColumnName("mode").HasMaxLength(9).HasDefaultValue("legacy");
            row.Property(r => r.Digits).HasColumnName("digits");
            row.Property(r => r.First).HasColumnName("first");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
            row.Property(r => r.Reason).HasColumnName("reason").HasMaxLength(240);
        });
        builder.Entity<NumberAssignment>(row =>
        {
            row.ToTable("number_assignment", rules => rules.HasCheckConstraint("ck_number_assignment",
                "series_revision >= 0 AND (sequence IS NOT NULL AND sequence BETWEEN 1 AND 999999999999 " +
                "OR sequence IS NULL AND series_revision > 0 AND request_id IS NULL)"));
            row.HasKey(r => new { r.TenantId, r.OrderId }).HasName("pk_number_assignment");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Sequence }).IsUnique().HasDatabaseName("ux_assignment_serial");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.ActorId, r.RequestId })
                .IsUnique().HasDatabaseName("ux_assignment_retry");
            row.HasOne<RegisteredOrder>().WithOne()
                .HasForeignKey<NumberAssignment>(r => new { r.TenantId, r.OrderId, r.CompanyId, r.CustomerId })
                .HasPrincipalKey<RegisteredOrder>(r => new { r.TenantId, r.Id, r.CompanyId, r.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assignment_order");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.OrderId).HasColumnName("order_id");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.Sequence).HasColumnName("sequence");
            row.Property(r => r.SeriesRevision).HasColumnName("series_revision");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.RequestId).HasColumnName("request_id");
        });
        builder.Entity<SavedLetter>(row =>
        {
            row.ToTable("order_letter", checks =>
                checks.HasCheckConstraint("ck_letter_digest", "digest ~ '^[0-9A-F]{64}$' AND length(content) > 0"));
            row.HasKey(r => new { r.TenantId, r.OrderId }).HasName("pk_order_letter");
            row.HasOne<RegisteredOrder>().WithOne()
                .HasForeignKey<SavedLetter>(r => new { r.TenantId, r.OrderId, r.CompanyId, r.CustomerId })
                .HasPrincipalKey<RegisteredOrder>(r => new { r.TenantId, r.Id, r.CompanyId, r.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_letter_order");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.OrderId).HasColumnName("order_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(1048576);
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
        });
    }
}
