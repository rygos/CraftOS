using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.CustomerPortal;

internal sealed record CaseGrant(Guid TenantId, Guid Id, Guid CustomerId, Guid CompanyId, Guid OrderId, Guid UserId,
    string Label, Guid ActorId, DateTime OccurredAt, Guid? RevokedBy, DateTime? RevokedAt);
internal sealed record DeliveredConfirmation(Guid TenantId, Guid GrantId, Guid OrderId, Guid ActorId,
    DateTime SentAt, DateTime IssuedAt, string Content, string Digest);
internal sealed record CaseRating(Guid TenantId, Guid GrantId, int Score, string? Comment, DateTime SubmittedAt);

public sealed class CustomerPortalDbContext(DbContextOptions<CustomerPortalDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "portal"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "portal"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("portal");
        builder.Entity<CaseGrant>(table =>
        {
            table.ToTable("case_grant", t =>
            {
                t.HasCheckConstraint("ck_case_label", "length(btrim(label)) > 0");
                t.HasCheckConstraint("ck_case_revoked", "(revoked_by IS NULL) = (revoked_at IS NULL)");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_case_grant");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.CustomerId).HasColumnName("customer_id");
            table.Property(c => c.CompanyId).HasColumnName("company_id");
            table.Property(c => c.OrderId).HasColumnName("order_id");
            table.Property(c => c.UserId).HasColumnName("user_id");
            table.Property(c => c.Label).HasColumnName("label").HasMaxLength(120);
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.Property(c => c.RevokedBy).HasColumnName("revoked_by");
            table.Property(c => c.RevokedAt).HasColumnName("revoked_at").IsConcurrencyToken();
            table.HasIndex(c => new { c.TenantId, c.OrderId, c.UserId }).IsUnique()
                .HasFilter("revoked_at IS NULL").HasDatabaseName("ux_active_release");
            table.HasIndex(c => new { c.TenantId, c.UserId, c.Id }).HasDatabaseName("ix_own_cases");
            table.HasIndex(c => new { c.TenantId, c.CustomerId, c.OrderId }).HasDatabaseName("ix_released_order");
        });
        builder.Entity<DeliveredConfirmation>(row =>
        {
            row.ToTable("order_confirmation", checks => checks.HasCheckConstraint("ck_confirmation_digest",
                "digest ~ '^[0-9A-F]{64}$' AND length(content) > 0 AND sent_at >= issued_at"));
            row.HasKey(r => new { r.TenantId, r.GrantId }).HasName("pk_order_confirmation");
            row.HasOne<CaseGrant>().WithOne().HasForeignKey<DeliveredConfirmation>(r => new { r.TenantId, r.GrantId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_confirmation_grant");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.GrantId).HasColumnName("grant_id");
            row.Property(r => r.OrderId).HasColumnName("order_id");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.SentAt).HasColumnName("sent_at");
            row.Property(r => r.IssuedAt).HasColumnName("issued_at");
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(1048576);
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
        });
        builder.Entity<CaseRating>(table =>
        {
            table.ToTable("case_rating", t => t.HasCheckConstraint("ck_rating_scale", "score BETWEEN 1 AND 5"));
            table.HasKey(c => new { c.TenantId, c.GrantId }).HasName("pk_case_rating");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.GrantId).HasColumnName("grant_id");
            table.Property(c => c.Score).HasColumnName("score");
            table.Property(c => c.Comment).HasColumnName("comment").HasMaxLength(800);
            table.Property(c => c.SubmittedAt).HasColumnName("submitted_at");
            table.HasOne<CaseGrant>().WithOne().HasForeignKey<CaseRating>(c => new { c.TenantId, c.GrantId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_rating_release");
        });
    }
}

public sealed class CustomerPortalDesignTimeFactory : IDesignTimeDbContextFactory<CustomerPortalDbContext>
{
    public CustomerPortalDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CustomerPortalDbContext>();
        CustomerPortalDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new CustomerPortalDbContext(options.Options);
    }
}
