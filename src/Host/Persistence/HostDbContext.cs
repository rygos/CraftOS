using Microsoft.EntityFrameworkCore;

namespace CraftOS.Host.Persistence;

public sealed class HostDbContext(DbContextOptions<HostDbContext> options) : DbContext(options)
{
    public const string Schema = "craftos_host";
    public const string FoundationKey = "foundation";
    public const int FoundationVersion = 1;

    public DbSet<HostCapability> Capabilities => Set<HostCapability>();

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, postgres => postgres.MigrationsHistoryTable("__ef_migrations_history", Schema));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<HostCapability>(table =>
        {
            table.ToTable("capability", Schema, definition =>
                definition.HasCheckConstraint("ck_host_capability_version", "version > 0"));
            table.HasKey(item => item.Key).HasName("pk_host_capability");
            table.Property(item => item.Key).HasColumnName("key").HasMaxLength(48);
            table.Property(item => item.Version).HasColumnName("version");
            table.HasData(new HostCapability(FoundationKey, FoundationVersion));
        });
    }
}

public sealed record HostCapability(string Key, int Version);
