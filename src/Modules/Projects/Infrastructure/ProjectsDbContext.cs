using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.Projects;

internal sealed record RegisteredOrder(Guid TenantId, Guid Id, Guid CustomerId, Guid CompanyId,
    string Number, string Title, Guid ActorId, DateTime OccurredAt);

public sealed class ProjectsDbContext(DbContextOptions<ProjectsDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "projects"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "projects"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("projects");
        OrderOriginModel.Configure(builder);
        OrderDocumentsModel.Configure(builder);
        ProjectJournal.Configure(builder);
        PeriodReceiptModel.Configure(builder);
        ContractJournal.Configure(builder);
        builder.Entity<RegisteredProject>(table =>
        {
            table.ToTable("project", t =>
            {
                t.HasCheckConstraint("ck_project_number", "number ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'");
                t.HasCheckConstraint("ck_project_name", "length(btrim(name)) > 0");
                t.HasCheckConstraint("ck_project_allocation", "(series_revision IS NULL OR series_revision > 0) " +
                    "AND (sequence IS NULL OR (sequence >= 1 AND sequence <= 999999999999 AND " +
                    "series_revision IS NOT NULL AND request_id IS NOT NULL))");
                t.HasCheckConstraint("ck_project_request", "(request_id IS NULL AND request_membership_id IS NULL) " +
                    "OR (request_id IS NOT NULL AND request_membership_id IS NOT NULL AND " +
                    "request_id <> '00000000-0000-0000-0000-000000000000'::uuid AND " +
                    "request_membership_id <> '00000000-0000-0000-0000-000000000000'::uuid)");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_project");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.CustomerId).HasColumnName("customer_id");
            table.Property(c => c.CompanyId).HasColumnName("company_id");
            table.Property(c => c.Number).HasColumnName("number").HasMaxLength(32);
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(160);
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.Property(c => c.RequestId).HasColumnName("request_id");
            table.Property(c => c.RequestMembershipId).HasColumnName("request_membership_id");
            table.Property(c => c.SeriesRevision).HasColumnName("series_revision");
            table.Property(c => c.Sequence).HasColumnName("sequence");
            table.HasIndex(c => new { c.TenantId, c.CompanyId, c.Sequence }).IsUnique().HasDatabaseName("ux_project_sequence");
            table.HasIndex(c => new { c.TenantId, c.CompanyId, c.ActorId, c.RequestId })
                .IsUnique().HasDatabaseName("ux_project_request");
            table.HasIndex(c => new { c.TenantId, c.CompanyId, c.Number }).IsUnique().HasDatabaseName("ux_company_project");
            table.HasIndex(c => new { c.TenantId, c.CustomerId, c.Id }).HasDatabaseName("ix_project_customer");
        });
        builder.Entity<RegisteredOrder>(table =>
        {
            table.ToTable("customer_order", t =>
            {
                t.HasCheckConstraint("ck_order_number", "number ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'");
                t.HasCheckConstraint("ck_order_title", "length(btrim(title)) > 0");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_customer_order");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.CustomerId).HasColumnName("customer_id");
            table.Property(c => c.CompanyId).HasColumnName("company_id");
            table.Property(c => c.Number).HasColumnName("number").HasMaxLength(32);
            table.Property(c => c.Title).HasColumnName("title").HasMaxLength(160);
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasIndex(c => new { c.TenantId, c.CompanyId, c.Number }).IsUnique().HasDatabaseName("ux_company_order");
            table.HasIndex(c => new { c.TenantId, c.CustomerId, c.OccurredAt, c.Id }).HasDatabaseName("ix_order_history");
        });
    }
}

public sealed class ProjectsDesignTimeFactory : IDesignTimeDbContextFactory<ProjectsDbContext>
{
    public ProjectsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ProjectsDbContext>();
        ProjectsDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new ProjectsDbContext(options.Options);
    }
}
