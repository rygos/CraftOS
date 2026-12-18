using Microsoft.EntityFrameworkCore;

namespace CraftOS.Inventory.Infrastructure;

internal sealed record TrackingRule(Guid TenantId, Guid CompanyId, Guid VariantId, long Revision,
    bool Serial, bool Batch, string Reason, Guid ActorId, DateTime OccurredAt);

internal sealed record EntryPrice(Guid TenantId, Guid CompanyId, Guid AccountId, long Sequence, long Revision,
    decimal UnitCost, string Reason, Guid ActorId, DateTime OccurredAt);

internal sealed record MaterialOrder(Guid TenantId, Guid CompanyId, Guid AccountId, Guid RequestId,
    Guid CustomerId, Guid OrderId, string Number, Guid ActorId, DateTime OccurredAt);

internal sealed record MaterialReturn(Guid TenantId, Guid CompanyId, Guid AccountId, long Sequence,
    Guid RequestId, decimal Quantity, Guid ActorId, DateTime OccurredAt);

internal sealed record MaterialHold(Guid TenantId, Guid CompanyId, Guid AccountId, Guid ReservationId,
    long Revision, Guid RequestId, Guid PlaceId, string? Serial, string? Batch, decimal Delta,
    string Action, string Reason, Guid ActorId, DateTime OccurredAt, decimal PickedDelta = 0m);

public sealed partial class InventoryDbContext
{
    private static void MovementModel(ModelBuilder builder)
    {
        builder.Entity<StockEntry>(row =>
        {
            row.Property(r => r.Action).HasColumnName("action").HasMaxLength(20);
            row.Property(r => r.Serial).HasColumnName("serial").HasMaxLength(64);
            row.Property(r => r.Batch).HasColumnName("batch").HasMaxLength(64);
            row.Property(r => r.OriginVariant).HasColumnName("origin_variant");
            row.Property(r => r.RelatedAccount).HasColumnName("related_account");
            row.Property(r => r.RelatedSequence).HasColumnName("related_sequence");
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(r => r.Layers).HasColumnName("layers").HasColumnType("jsonb");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.OriginVariant, r.Serial }).IsUnique()
                .HasFilter("origin_variant IS NOT NULL").HasDatabaseName("ux_serial_receipt");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Serial, r.Batch }).HasDatabaseName("ix_stock_labels");
            row.ToTable("stock_entry", t => t.HasCheckConstraint("ck_stock_trace", """
                (serial IS NULL OR (length(serial) > 0 AND abs(delta) = 1))
                AND (batch IS NULL OR length(batch) > 0)
                AND (origin_variant IS NULL OR (serial IS NOT NULL AND kind IN ('in', 'consign') AND action IS NULL))
                AND ((action IS NULL AND related_account IS NULL AND related_sequence IS NULL)
                   OR (action IS NOT NULL AND related_account IS NOT NULL AND related_sequence > 0
                       AND related_sequence IS NOT NULL AND
                       ((action IN ('move-in','rest','reverse-out') AND kind = 'in')
                        OR (action IN ('move-out','reverse-in') AND kind = 'out'))))
                """));
        });
        builder.Entity<TrackingRule>(row =>
        {
            Versioned(row);
            row.ToTable("tracking_rule", t => t.HasCheckConstraint("ck_tracking_revision", "revision > 0"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.VariantId, r.Revision });
            row.Property(r => r.VariantId).HasColumnName("variant_id");
            row.Property(r => r.Serial).HasColumnName("serial");
            row.Property(r => r.Batch).HasColumnName("batch");
        });
        builder.Entity<EntryPrice>(row =>
        {
            Versioned(row);
            row.ToTable("entry_price", t => t.HasCheckConstraint("ck_entry_price", "revision > 0 AND unit_cost >= 0"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.AccountId, r.Sequence, r.Revision });
            row.Property(r => r.AccountId).HasColumnName("account_id");
            row.Property(r => r.Sequence).HasColumnName("sequence");
            row.Property(r => r.UnitCost).HasColumnName("unit_cost").HasPrecision(15, 6);
            row.HasOne<StockEntry>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.AccountId, r.Sequence })
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<MaterialOrder>(row =>
        {
            Scoped(row);
            row.ToTable("material_order");
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.RequestId });
            row.Property(r => r.AccountId).HasColumnName("account_id");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.OrderId).HasColumnName("order_id");
            row.Property(r => r.Number).HasColumnName("number");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.OrderId });
            row.HasOne<StockAccount>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.AccountId })
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<MaterialReturn>(row =>
        {
            Scoped(row);
            row.ToTable("material_return", t => t.HasCheckConstraint("ck_return_quantity", "quantity > 0"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.RequestId });
            row.Property(r => r.AccountId).HasColumnName("account_id");
            row.Property(r => r.Sequence).HasColumnName("sequence");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.Quantity).HasColumnName("quantity").HasPrecision(15, 6);
            row.HasOne<StockEntry>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.AccountId, r.Sequence })
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<MaterialHold>(row =>
        {
            ForAccount(row, "material_hold");
            row.ToTable("material_hold", t => t.HasCheckConstraint("ck_hold_action",
                "(action = 'reserve' AND revision = 1 AND delta > 0 AND picked_delta = 0) OR " +
                "(revision > 1 AND ((action = 'release' AND delta < 0 AND picked_delta = 0) OR " +
                "(action = 'pick' AND delta = 0 AND picked_delta > 0) OR " +
                "(action = 'put-back' AND delta = 0 AND picked_delta < 0) OR " +
                "(action = 'issue' AND delta < 0 AND picked_delta = delta)))"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.ReservationId, r.Revision });
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.RequestId }).IsUnique();
            row.Property(r => r.ReservationId).HasColumnName("reservation_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.PlaceId).HasColumnName("place_id");
            row.Property(r => r.Serial).HasColumnName("serial").HasMaxLength(64);
            row.Property(r => r.Batch).HasColumnName("batch").HasMaxLength(64);
            row.Property(r => r.Delta).HasColumnName("delta").HasPrecision(15, 6);
            row.Property(r => r.PickedDelta).HasColumnName("picked_delta").HasPrecision(15, 6);
            row.Property(r => r.Action).HasColumnName("action").HasMaxLength(16);
            row.HasOne<StorageBin>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.PlaceId })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
