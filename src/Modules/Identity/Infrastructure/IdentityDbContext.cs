using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.Identity;

internal sealed record UserAccount(Guid Id, string Handle, string DisplayName, string Theme, string Density, bool Enabled, long Revision);
internal sealed record UserChange(Guid UserId, long Revision, Guid ActorId, string Action, DateTime OccurredAt);

public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, postgres => postgres.MigrationsHistoryTable("__ef_migrations_history", "identity"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, postgres => postgres.MigrationsHistoryTable("__ef_migrations_history", "identity"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("identity");
        AccessModel.Configure(builder);
        OfflineModel.Configure(builder);
        PermissionModel.Configure(builder);
        FactorModel.Configure(builder);
        PrivacyModel.Configure(builder);
        builder.Entity<UserAccount>(table =>
        {
            table.ToTable("account", t =>
            {
                t.HasCheckConstraint("ck_account_handle", "handle ~ '^[a-z][a-z0-9._-]{2,47}$'");
                t.HasCheckConstraint("ck_account_display_name", "length(btrim(display_name)) > 0");
                t.HasCheckConstraint("ck_account_theme", "theme IN ('system', 'light', 'dark')");
                t.HasCheckConstraint("ck_account_density", "density IN ('standard', 'compact')");
                t.HasCheckConstraint("ck_account_revision", "revision > 0");
            });
            table.HasKey(a => a.Id).HasName("pk_account");
            table.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(a => a.Handle).HasColumnName("handle").HasMaxLength(48);
            table.HasIndex(a => a.Handle).IsUnique().HasDatabaseName("uq_account_handle");
            table.Property(a => a.DisplayName).HasColumnName("display_name").HasMaxLength(120);
            table.Property(a => a.Theme).HasColumnName("theme").HasMaxLength(10);
            table.Property(a => a.Density).HasColumnName("density").HasMaxLength(10);
            table.Property(a => a.Enabled).HasColumnName("enabled");
            table.Property(a => a.Revision).HasColumnName("revision").IsConcurrencyToken();
        });
        builder.Entity<UserChange>(table =>
        {
            table.ToTable("account_audit");
            table.HasKey(a => new { a.UserId, a.Revision }).HasName("pk_account_audit");
            table.Property(a => a.UserId).HasColumnName("user_id");
            table.Property(a => a.Revision).HasColumnName("revision");
            table.Property(a => a.ActorId).HasColumnName("actor_id");
            table.Property(a => a.Action).HasColumnName("action").HasMaxLength(40);
            table.Property(a => a.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<UserAccount>().WithMany().HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_audit_account");
        });
    }
}

public sealed class IdentityDesignTimeFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>();
        IdentityDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new IdentityDbContext(options.Options);
    }
}
