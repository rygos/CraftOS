using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.Sales.Infrastructure;

internal sealed record CostPolicy(Guid TenantId, long Revision, string Currency, decimal Wage, decimal Rate,
    int MinimumBps, string Reason, Guid ActorId, DateTime OccurredAt);
internal sealed record Calculation(Guid TenantId, Guid Id, Guid ActorId, Guid RequestId, string Digest,
    long PolicyRevision, string Title, DateOnly PriceDate, string State, string Rule, string Detail, DateTime OccurredAt);
internal sealed record Estimate(Guid TenantId, Guid Id, string Title, DateOnly PriceDate, string Currency,
    decimal Net, string Content, Guid ActorId, DateTime OccurredAt);

public sealed class SalesDbContext(DbContextOptions<SalesDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "sales"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "sales"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("sales");
        QuoteModel.Configure(builder);
        ApprovalModel.Configure(builder);
        GaebModel.Configure(builder);
        builder.Entity<CostPolicy>(m =>
        {
            m.ToTable("cost_policy", table =>
            {
                table.HasCheckConstraint("ck_policy_version", "revision >= 1");
                table.HasCheckConstraint("ck_policy_rates", "wage > 0 AND rate > 0 AND minimum_bps BETWEEN 0 AND 9999");
                table.HasCheckConstraint("ck_policy_reason", "length(btrim(reason)) > 0 AND currency ~ '^[A-Z]{3}$'");
            });
            m.HasKey(p => new { p.TenantId, p.Revision }).HasName("pk_cost_policy");
            m.Property(p => p.TenantId).HasColumnName("tenant_id");
            m.Property(p => p.Revision).HasColumnName("revision");
            m.Property(p => p.Currency).HasMaxLength(3).HasColumnName("currency");
            m.Property(p => p.Wage).HasPrecision(14, 4).HasColumnName("wage");
            m.Property(p => p.Rate).HasPrecision(14, 4).HasColumnName("rate");
            m.Property(p => p.MinimumBps).HasColumnName("minimum_bps");
            m.Property(p => p.Reason).HasMaxLength(240).HasColumnName("reason");
            m.Property(p => p.ActorId).HasColumnName("actor_id");
            m.Property(p => p.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<Calculation>(m =>
        {
            m.ToTable("calculation", table =>
            {
                table.HasCheckConstraint("ck_calculation_state", "state IN ('eligible','under-margin','incomplete')");
                table.HasCheckConstraint("ck_calculation_detail", "length(detail) BETWEEN 2 AND 1048576");
                table.HasCheckConstraint("ck_calculation_digest", "digest ~ '^[0-9A-F]{64}$'");
            });
            m.HasKey(x => new { x.TenantId, x.Id }).HasName("pk_calculation");
            m.HasIndex(x => new { x.TenantId, x.ActorId, x.RequestId }).IsUnique().HasDatabaseName("ux_calculation_request");
            m.Property(x => x.TenantId).HasColumnName("tenant_id");
            m.Property(x => x.Id).HasColumnName("id");
            m.Property(x => x.ActorId).HasColumnName("actor_id");
            m.Property(x => x.RequestId).HasColumnName("request_id");
            m.Property(x => x.PolicyRevision).HasColumnName("policy_revision");
            m.Property(x => x.Digest).HasColumnName("digest").HasMaxLength(64);
            m.Property(x => x.Title).HasColumnName("title").HasMaxLength(160);
            m.Property(x => x.PriceDate).HasColumnName("price_date");
            m.Property(x => x.Rule).HasColumnName("rule").HasMaxLength(40);
            m.Property(x => x.State).HasColumnName("state").HasMaxLength(20);
            m.Property(x => x.Detail).HasColumnName("detail");
            m.Property(x => x.OccurredAt).HasColumnName("occurred_at");
            m.HasOne<CostPolicy>().WithMany().HasForeignKey(x => new { x.TenantId, x.PolicyRevision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_calculation_policy");
        });
        builder.Entity<Estimate>(m =>
        {
            m.ToTable("estimate", table =>
            {
                table.HasCheckConstraint("ck_estimate_amount", "net > 0 AND currency ~ '^[A-Z]{3}$'");
                table.HasCheckConstraint("ck_estimate_content", "length(content) BETWEEN 2 AND 524288");
            });
            m.HasKey(x => new { x.TenantId, x.Id }).HasName("pk_estimate");
            m.Property(x => x.TenantId).HasColumnName("tenant_id");
            m.Property(x => x.Id).HasColumnName("id");
            m.Property(x => x.Title).HasColumnName("title").HasMaxLength(160);
            m.Property(x => x.PriceDate).HasColumnName("price_date");
            m.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            m.Property(x => x.Net).HasColumnName("net").HasPrecision(20, 2);
            m.Property(x => x.Content).HasColumnName("content");
            m.Property(x => x.ActorId).HasColumnName("actor_id");
            m.Property(x => x.OccurredAt).HasColumnName("occurred_at");
            m.HasOne<Calculation>().WithOne().HasForeignKey<Estimate>(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_estimate_calculation");
        });
    }
}

public sealed class SalesDesignTimeFactory : IDesignTimeDbContextFactory<SalesDbContext>
{
    public SalesDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SalesDbContext>();
        SalesDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new SalesDbContext(options.Options);
    }
}
