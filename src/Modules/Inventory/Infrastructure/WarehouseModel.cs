using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CraftOS.Inventory.Infrastructure;

internal sealed record Warehouse(Guid TenantId, Guid CompanyId, Guid Id, string Code, string Name, string Kind,
    Guid BranchId, string? Assignment, Guid ActorId, DateTime OccurredAt);

internal sealed record StorageLocation(Guid TenantId, Guid CompanyId, Guid WarehouseId, Guid Id,
    string Code, string Name, Guid ActorId, DateTime OccurredAt);

internal sealed record StorageBin(Guid TenantId, Guid CompanyId, Guid WarehouseId, Guid LocationId, Guid Id,
    string Code, string Name, bool Initial, Guid ActorId, DateTime OccurredAt);

internal sealed record WarehouseGrant(Guid TenantId, Guid CompanyId, Guid WarehouseId, Guid MembershipId,
    Guid UserId, long Revision, string Access, string Reason, Guid ActorId, DateTime OccurredAt);

internal sealed record BinPermit(Guid TenantId, Guid CompanyId, Guid PlaceId, long Revision, bool Allowed,
    string Reason, Guid ActorId, DateTime OccurredAt);

internal sealed record MaterialSafety(Guid TenantId, Guid CompanyId, Guid VariantId, long Revision,
    string Number, string Name, string? Reference, string? Information, bool Approved, string Reason,
    Guid ActorId, DateTime OccurredAt);

public sealed partial class InventoryDbContext
{
    private static void StorageModel(ModelBuilder builder)
    {
        builder.Entity<Warehouse>(row =>
        {
            Named(row);
            row.ToTable("warehouse", t => t.HasCheckConstraint("ck_warehouse_kind",
                "(kind IN ('main','outside') AND assignment IS NULL) OR " +
                "(kind IN ('vehicle','site') AND assignment IS NOT NULL AND length(assignment) > 0)"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id }).HasName("pk_warehouse");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Code }).IsUnique().HasDatabaseName("ux_warehouse_code");
            row.Property(r => r.Kind).HasColumnName("kind").HasMaxLength(12);
            row.Property(r => r.BranchId).HasColumnName("branch_id");
            row.Property(r => r.Assignment).HasColumnName("assignment").HasMaxLength(120);
        });
        builder.Entity<StorageLocation>(row =>
        {
            Named(row);
            InWarehouse(row);
            row.ToTable("storage_location");
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.WarehouseId, r.Id }).HasName("pk_storage_location");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.WarehouseId, r.Code }).IsUnique()
                .HasDatabaseName("ux_location_code");
        });
        builder.Entity<StorageBin>(row =>
        {
            Named(row);
            row.ToTable("storage_bin");
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id }).HasName("pk_storage_bin");
            row.Property(r => r.WarehouseId).HasColumnName("warehouse_id");
            row.Property(r => r.LocationId).HasColumnName("location_id");
            row.Property(r => r.Initial).HasColumnName("initial");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.WarehouseId, r.LocationId, r.Code }).IsUnique()
                .HasDatabaseName("ux_bin_code");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.WarehouseId }).IsUnique()
                .HasFilter("initial").HasDatabaseName("ux_initial_bin");
            row.HasOne<StorageLocation>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.CompanyId, r.WarehouseId, r.LocationId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_bin_location");
        });
        builder.Entity<WarehouseGrant>(row =>
        {
            Versioned(row);
            InWarehouse(row);
            row.ToTable("warehouse_grant", t => t.HasCheckConstraint("ck_warehouse_grant",
                "revision > 0 AND access IN ('none','read','book')"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.WarehouseId, r.MembershipId, r.Revision })
                .HasName("pk_warehouse_grant");
            row.Property(r => r.MembershipId).HasColumnName("membership_id");
            row.Property(r => r.UserId).HasColumnName("user_id");
            row.Property(r => r.Access).HasColumnName("access").HasMaxLength(4);
        });
        builder.Entity<BinPermit>(row =>
        {
            Versioned(row);
            row.ToTable("bin_permit", t => t.HasCheckConstraint("ck_bin_permit_revision", "revision > 0"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.PlaceId, r.Revision }).HasName("pk_bin_permit");
            row.Property(r => r.PlaceId).HasColumnName("place_id");
            row.Property(r => r.Allowed).HasColumnName("allowed");
            row.HasOne<StorageBin>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.PlaceId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_permit_bin");
        });
        builder.Entity<MaterialSafety>(row =>
        {
            Versioned(row);
            row.ToTable("material_safety", t => t.HasCheckConstraint("ck_material_safety",
                "revision > 0 AND ((reference IS NULL AND information IS NULL AND NOT approved) " +
                "OR (reference IS NOT NULL AND information IS NOT NULL))"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.VariantId, r.Revision }).HasName("pk_material_safety");
            row.Property(r => r.VariantId).HasColumnName("variant_id");
            row.Property(r => r.Number).HasColumnName("number").HasMaxLength(48);
            row.Property(r => r.Name).HasColumnName("name").HasMaxLength(120);
            row.Property(r => r.Reference).HasColumnName("reference").HasMaxLength(160);
            row.Property(r => r.Information).HasColumnName("information").HasMaxLength(1200);
            row.Property(r => r.Approved).HasColumnName("approved");
        });
        builder.Entity<StockEntry>(row =>
        {
            row.ToTable("stock_entry", t => t.HasCheckConstraint("ck_entry_place", """
                (place_id IS NULL AND kind IS NULL OR place_id IS NOT NULL AND kind IS NOT NULL AND
                ((kind IN ('in','consign','take') AND delta > 0) OR (kind IN ('out','return') AND delta < 0)))
                AND ((COALESCE(kind, 'in') IN ('in','out') AND supplier_id IS NULL AND supplier_name IS NULL AND supplier_number IS NULL)
                   OR (kind IS NOT NULL AND kind IN ('consign','take','return') AND supplier_id IS NOT NULL
                       AND supplier_name IS NOT NULL AND supplier_number IS NOT NULL))
                AND ((safety_revision IS NULL AND permit_revision IS NULL)
                   OR (safety_revision IS NOT NULL AND permit_revision IS NOT NULL AND place_id IS NOT NULL))
                """));
            row.Property(r => r.PlaceId).HasColumnName("place_id");
            row.Property(r => r.Kind).HasColumnName("kind").HasMaxLength(12);
            row.Property(r => r.SupplierId).HasColumnName("supplier_id");
            row.Property(r => r.SupplierNumber).HasColumnName("supplier_number");
            row.Property(r => r.SupplierName).HasColumnName("supplier_name");
            row.Property(r => r.SafetyRevision).HasColumnName("safety_revision");
            row.Property(r => r.PermitRevision).HasColumnName("permit_revision");
            row.HasOne<StorageBin>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.PlaceId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_entry_bin");
        });
    }

    private static void InWarehouse<T>(EntityTypeBuilder<T> row) where T : class
    {
        row.Property<Guid>("WarehouseId").HasColumnName("warehouse_id");
        row.HasOne<Warehouse>().WithMany().HasForeignKey("TenantId", "CompanyId", "WarehouseId")
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void Named<T>(EntityTypeBuilder<T> row) where T : class
    {
        Scoped(row);
        row.Property<Guid>("Id").HasColumnName("id");
        row.Property<string>("Code").HasColumnName("code").HasMaxLength(48);
        row.Property<string>("Name").HasColumnName("name").HasMaxLength(120);
    }

    private static void Versioned<T>(EntityTypeBuilder<T> row) where T : class
    {
        Scoped(row);
        row.Property<long>("Revision").HasColumnName("revision");
        row.Property<string>("Reason").HasColumnName("reason").HasMaxLength(300);
    }
}
