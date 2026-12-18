using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CraftOS.Purchasing.Infrastructure;

internal sealed record DeliveryPromise(Guid TenantId, Guid CompanyId, Guid OrderId, Guid DemandId, long Revision,
    DateOnly ExpectedOn, string Reason, Guid ActorId, DateTime OccurredAt);

internal sealed record GoodsReceipt(Guid TenantId, Guid CompanyId, Guid Id, Guid RequestId, Guid SupplierId,
    Guid OrderId, Guid DemandId, Guid PostingId, Guid? AccountId, Guid PlaceId, decimal Quantity, DateOnly ArrivedOn,
    string Slip, int SlipLine, string? Note, Guid ActorId, DateTime OccurredAt);

internal sealed record GoodsDecision(Guid TenantId, Guid CompanyId, Guid ReceiptId, long Revision,
    string Status, string Reason, Guid ActorId, DateTime OccurredAt);

public sealed partial class PurchasingDbContext
{
    private static void ConfigureGoods(ModelBuilder builder)
    {
        builder.Entity<DeliveryPromise>(row =>
        {
            DeliveryLine(row, "delivery_promise");
            row.ToTable("delivery_promise", t => t.HasCheckConstraint("ck_delivery_promise",
                "revision > 0 AND length(reason) > 0"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.DemandId, r.Revision }).HasName("pk_delivery_promise");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.ExpectedOn).HasColumnName("expected_on");
            row.Property(r => r.Reason).HasColumnName("reason").HasMaxLength(300);
        });
        builder.Entity<GoodsReceipt>(row =>
        {
            Supplied(row, "goods_receipt");
            DeliveryLine(row, "goods_receipt");
            row.ToTable("goods_receipt", t => t.HasCheckConstraint("ck_goods_receipt",
                "quantity > 0 AND slip_line BETWEEN 1 AND 999999 AND length(slip) > 0"));
            row.Property(r => r.PostingId).HasColumnName("posting_id");
            row.Property(r => r.PlaceId).HasColumnName("place_id");
            row.Property(r => r.AccountId).HasColumnName("account_id");
            row.Property(r => r.Quantity).HasColumnName("quantity").HasPrecision(15, 6);
            row.Property(r => r.ArrivedOn).HasColumnName("arrived_on");
            row.Property(r => r.Slip).HasColumnName("slip").HasMaxLength(64);
            row.Property(r => r.SlipLine).HasColumnName("slip_line");
            row.Property(r => r.Note).HasColumnName("note").HasMaxLength(500);
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.SupplierId, r.Slip, r.SlipLine })
                .IsUnique().HasDatabaseName("ux_goods_receipt_slip");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.PostingId })
                .IsUnique().HasDatabaseName("ux_goods_receipt_posting");
        });
        builder.Entity<GoodsDecision>(row =>
        {
            Scoped(row);
            row.ToTable("goods_decision", t => t.HasCheckConstraint("ck_goods_decision",
                "revision > 0 AND status IN ('blocked','accepted','rejected') AND length(reason) > 0"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.ReceiptId, r.Revision }).HasName("pk_goods_decision");
            row.Property(r => r.ReceiptId).HasColumnName("receipt_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Status).HasColumnName("status").HasMaxLength(16);
            row.Property(r => r.Reason).HasColumnName("reason").HasMaxLength(300);
            row.HasOne<GoodsReceipt>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.ReceiptId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_goods_decision_receipt");
        });
    }

    private static void DeliveryLine<T>(EntityTypeBuilder<T> row, string table) where T : class
    {
        OrderChild(row, table);
        row.Property<Guid>("DemandId").HasColumnName("demand_id");
        row.HasOne<PurchaseOrigin>().WithMany().HasForeignKey("TenantId", "CompanyId", "DemandId")
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_" + table + "_origin");
    }
}
