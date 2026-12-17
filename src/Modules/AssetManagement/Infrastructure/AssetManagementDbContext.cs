using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.AssetManagement;

internal sealed record Equipment(Guid TenantId, Guid Id, Guid CustomerId, Guid PropertyId, string Number,
    string Name, Guid OwnerMembershipId, Guid ActorId, DateTime OccurredAt);
internal sealed record SparePosition(Guid TenantId, Guid Id, Guid EquipmentId, string Number, string Name,
    Guid VariantId, Guid? InstalledLabelId, Guid? InstalledVariantId, string? Batch, string? Serial,
    long Revision, Guid ActorId, DateTime OccurredAt);
internal sealed record ComponentChange(Guid TenantId, Guid PositionId, long Revision, Guid LabelId,
    Guid VariantId, Guid ActorId, DateTime OccurredAt);

public sealed class AssetManagementDbContext(DbContextOptions<AssetManagementDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "assets"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "assets"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("assets");
        builder.Entity<Equipment>(table =>
        {
            table.ToTable("equipment", t =>
            {
                t.HasCheckConstraint("ck_equipment_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_equipment");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.CustomerId).HasColumnName("customer_id");
            table.Property(c => c.PropertyId).HasColumnName("property_id");
            table.Property(c => c.Number).HasColumnName("number").HasMaxLength(48);
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(160);
            table.Property(c => c.OwnerMembershipId).HasColumnName("owner_membership_id");
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasIndex(c => new { c.TenantId, c.Number }).IsUnique()
                .HasDatabaseName("ux_equipment_number");
            table.HasIndex(c => new { c.TenantId, c.OwnerMembershipId, c.Id })
                .HasDatabaseName("ix_equipment_owner");
        });
        builder.Entity<SparePosition>(table =>
        {
            table.ToTable("spare_position", t =>
            {
                t.HasCheckConstraint("ck_spare_position_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
                t.HasCheckConstraint("ck_spare_position_revision", "revision > 0");
                t.HasCheckConstraint("ck_spare_position_binding", "(installed_label_id IS NULL) = (installed_variant_id IS NULL)");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_spare_position");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.EquipmentId).HasColumnName("equipment_id");
            table.Property(c => c.Number).HasColumnName("number").HasMaxLength(48);
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(160);
            table.Property(c => c.VariantId).HasColumnName("variant_id");
            table.Property(c => c.InstalledLabelId).HasColumnName("installed_label_id");
            table.Property(c => c.InstalledVariantId).HasColumnName("installed_variant_id");
            table.Property(c => c.Batch).HasColumnName("batch").HasMaxLength(64);
            table.Property(c => c.Serial).HasColumnName("serial").HasMaxLength(64);
            table.Property(c => c.Revision).HasColumnName("revision").IsConcurrencyToken();
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<Equipment>().WithMany().HasForeignKey(c => new { c.TenantId, c.EquipmentId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_spare_position_equipment");
            table.HasIndex(c => new { c.TenantId, c.EquipmentId, c.Number }).IsUnique()
                .HasDatabaseName("ux_spare_position_number");
            table.HasIndex(c => new { c.TenantId, c.InstalledVariantId, c.Serial }).IsUnique()
                .HasFilter("serial IS NOT NULL").HasDatabaseName("ux_spare_position_serial");
        });
        builder.Entity<ComponentChange>(table =>
        {
            table.ToTable("component_change", t =>
            {
                t.HasCheckConstraint("ck_component_change_revision", "revision > 1");
            });
            table.HasKey(c => new { c.TenantId, c.PositionId, c.Revision }).HasName("pk_component_change");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.PositionId).HasColumnName("position_id");
            table.Property(c => c.Revision).HasColumnName("revision");
            table.Property(c => c.LabelId).HasColumnName("label_id");
            table.Property(c => c.VariantId).HasColumnName("variant_id");
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<SparePosition>().WithMany().HasForeignKey(c => new { c.TenantId, c.PositionId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_component_change_position");
        });
    }
}

public sealed class AssetManagementDesignTimeFactory : IDesignTimeDbContextFactory<AssetManagementDbContext>
{
    public AssetManagementDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AssetManagementDbContext>();
        AssetManagementDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new AssetManagementDbContext(options.Options);
    }
}
