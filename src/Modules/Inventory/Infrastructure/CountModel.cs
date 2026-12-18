using Microsoft.EntityFrameworkCore;

namespace CraftOS.Inventory.Infrastructure;

internal sealed record CountStep(Guid TenantId, Guid CompanyId, Guid CountId, long Revision, Guid RequestId,
    Guid WarehouseId, Guid AccountId, Guid PlaceId, Guid LabelId, long Sequence, long Tracking,
    string? Serial, string? Batch, decimal Expected, decimal Counted, string Action, string Reason,
    long? Posting, Guid ActorId, DateTime OccurredAt);

public sealed partial class InventoryDbContext
{
    private static void CountModel(ModelBuilder builder)
    {
        builder.Entity<CountStep>(row =>
        {
            ForAccount(row, "stock_count");
            row.ToTable("stock_count", t => t.HasCheckConstraint("ck_stock_count_step", """
                revision >= 1 AND sequence >= 0 AND tracking >= 0 AND expected >= 0 AND counted >= 0
                AND (serial IS NULL OR (expected IN (0,1) AND counted IN (0,1)))
                AND ((revision = 1 AND action = 'count') OR
                     (revision > 1 AND action IN ('recount', 'approve', 'reject')))
                AND ((action = 'approve' AND counted <> expected AND posting IS NOT NULL AND posting = sequence + 1)
                     OR (action <> 'approve' AND posting IS NULL))
                """));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.CountId, r.Revision });
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.RequestId }).IsUnique();
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.WarehouseId, r.CountId });
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.AccountId, r.Posting }).IsUnique()
                .HasFilter("posting IS NOT NULL");
            row.Property(r => r.CountId).HasColumnName("count_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.WarehouseId).HasColumnName("warehouse_id");
            row.Property(r => r.PlaceId).HasColumnName("place_id");
            row.Property(r => r.LabelId).HasColumnName("label_id");
            row.Property(r => r.Sequence).HasColumnName("sequence");
            row.Property(r => r.Tracking).HasColumnName("tracking");
            row.Property(r => r.Serial).HasColumnName("serial").HasMaxLength(64);
            row.Property(r => r.Batch).HasColumnName("batch").HasMaxLength(64);
            row.Property(r => r.Expected).HasColumnName("expected").HasPrecision(15, 6);
            row.Property(r => r.Counted).HasColumnName("counted").HasPrecision(15, 6);
            row.Property(r => r.Action).HasColumnName("action").HasMaxLength(10);
            row.Property(r => r.Posting).HasColumnName("posting");
            row.HasOne<StorageBin>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.PlaceId })
                .OnDelete(DeleteBehavior.Restrict);
            row.HasOne<Warehouse>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.WarehouseId })
                .OnDelete(DeleteBehavior.Restrict);
            row.HasOne<StockEntry>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.AccountId, r.Posting })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
