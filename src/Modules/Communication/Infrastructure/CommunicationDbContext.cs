using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.Communication;

internal sealed record StoredMessage(Guid TenantId, Guid Id, Guid CustomerId, Guid? CompanyId,
    string ScopeKind, string Subject, string Body, bool Private, Guid ActorId, DateTime OccurredAt, Guid RequestId);

public sealed class CommunicationDbContext(DbContextOptions<CommunicationDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "communication"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "communication"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("communication");
        TaskModel.Configure(builder);
        builder.Entity<StoredMessage>(table =>
        {
            table.ToTable("customer_message", t =>
            {
                t.HasCheckConstraint("ck_message_scope", "(scope_kind = 'tenant' AND company_id IS NULL) OR (scope_kind = 'company' AND company_id IS NOT NULL)");
                t.HasCheckConstraint("ck_message_subject", "length(btrim(subject)) > 0");
                t.HasCheckConstraint("ck_message_body", "length(btrim(body)) > 0");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_customer_message");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.CustomerId).HasColumnName("customer_id");
            table.Property(c => c.CompanyId).HasColumnName("company_id");
            table.Property(c => c.ScopeKind).HasColumnName("scope_kind").HasMaxLength(7);
            table.Property(c => c.Subject).HasColumnName("subject").HasMaxLength(160);
            table.Property(c => c.Body).HasColumnName("body").HasMaxLength(4096);
            table.Property(c => c.Private).HasColumnName("private");
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.Property(c => c.RequestId).HasColumnName("request_id");
            table.HasIndex(c => new { c.TenantId, c.ActorId, c.RequestId }).IsUnique().HasDatabaseName("ux_actor_message");
            table.HasIndex(c => new { c.TenantId, c.CustomerId, c.OccurredAt, c.Id }).HasDatabaseName("ix_message_history");
        });
    }
}

public sealed class CommunicationDesignTimeFactory : IDesignTimeDbContextFactory<CommunicationDbContext>
{
    public CommunicationDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CommunicationDbContext>();
        CommunicationDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new CommunicationDbContext(options.Options);
    }
}
