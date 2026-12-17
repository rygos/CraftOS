using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.Tenancy;

public sealed class TenancyDbContext(DbContextOptions<TenancyDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, postgres => postgres.MigrationsHistoryTable("__ef_migrations_history", "tenancy"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("tenancy");
        OrganizationModel.Configure(builder);
        UnitModel.Configure(builder);
        SettingsModel.Configure(builder);
        SetupModel.Configure(builder);
        builder.Entity<Tenant>(table =>
        {
            table.ToTable("tenant", t =>
            {
                t.HasCheckConstraint("ck_tenant_name", "length(btrim(name)) > 0");
                t.HasCheckConstraint("ck_tenant_revision", "revision > 0");
            });
            table.HasKey(x => x.Id).HasName("pk_tenant");
            table.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(x => x.Name).HasColumnName("name").HasMaxLength(120);
            table.Property(x => x.Revision).HasColumnName("revision").IsConcurrencyToken();
            table.Property(x => x.CreatorId).HasColumnName("creator_id");
            table.Property(x => x.RequestId).HasColumnName("request_id");
            table.HasIndex(x => new { x.CreatorId, x.RequestId }).HasDatabaseName("uq_tenant_request").IsUnique();
        });
        builder.Entity<Membership>(table =>
        {
            table.ToTable("membership");
            table.HasKey(x => new { x.TenantId, x.UserId }).HasName("pk_membership");
            table.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("pg_catalog.uuidv7()");
            table.HasIndex(x => x.Id).IsUnique().HasDatabaseName("uq_membership_id");
            table.Property(x => x.TenantId).HasColumnName("tenant_id");
            table.Property(x => x.UserId).HasColumnName("user_id");
            table.HasIndex(x => x.UserId).HasDatabaseName("ix_membership_user");
            table.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_membership_tenant");
        });
        builder.Entity<Change>(table =>
        {
            table.ToTable("audit");
            table.HasKey(x => new { x.TenantId, x.Revision }).HasName("pk_audit");
            table.Property(x => x.TenantId).HasColumnName("tenant_id");
            table.Property(x => x.Revision).HasColumnName("revision");
            table.Property(x => x.ActorId).HasColumnName("actor_id");
            table.Property(x => x.Action).HasColumnName("action").HasMaxLength(40);
            table.Property(x => x.SubjectId).HasColumnName("subject_id");
            table.Property(x => x.CompanyId).HasColumnName("company_id");
            table.Property(x => x.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_audit_tenant");
        });
        builder.Entity<Activation>(table =>
        {
            table.ToTable("outbox");
            table.HasKey(x => new { x.TenantId, x.EventId }).HasName("pk_outbox");
            table.Property(x => x.TenantId).HasColumnName("tenant_id");
            table.Property(x => x.EventId).HasColumnName("event_id");
            table.Property(x => x.Envelope).HasColumnName("envelope").HasColumnType("jsonb");
            table.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_outbox_tenant");
        });
    }
}

internal sealed record Tenant(Guid Id, string Name, long Revision, Guid CreatorId, Guid RequestId);
internal sealed record Membership(Guid TenantId, Guid UserId)
{
    public Guid Id { get; init; }
}
internal sealed record Change(Guid TenantId, long Revision, Guid ActorId, string Action, Guid? SubjectId,
    DateTime OccurredAt, Guid? CompanyId);
internal sealed record Activation(Guid TenantId, Guid EventId, string Envelope);

public sealed class TenancyDesignTimeFactory : IDesignTimeDbContextFactory<TenancyDbContext>
{
    public TenancyDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<TenancyDbContext>();
        TenancyDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new TenancyDbContext(options.Options);
    }
}
