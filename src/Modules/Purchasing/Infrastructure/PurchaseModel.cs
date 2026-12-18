using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CraftOS.Purchasing.Infrastructure;

internal sealed record AuthorityLevel(Guid TenantId, Guid CompanyId, long Revision, string Content,
    Guid ActorId, DateTime OccurredAt);

internal sealed record PurchaseDemand(Guid TenantId, Guid CompanyId, Guid Id, Guid RequestId, Guid SupplierId,
    Guid? PlanId, string Content, Guid ActorId, DateTime OccurredAt)
{
    internal string? Warehouse { get; private set; }
    internal Guid? VariantId { get; private set; }
    internal string? Unit { get; private set; }
    internal decimal Quantity { get; private set; }
    internal DateOnly NeededBy { get; private set; }
}

internal sealed record PurchaseOrder(Guid TenantId, Guid CompanyId, Guid Id, Guid RequestId, Guid SupplierId,
    string Number, Guid ActorId, DateTime OccurredAt);

internal sealed record PurchaseOrigin(Guid TenantId, Guid CompanyId, Guid OrderId, Guid DemandId,
    Guid ActorId, DateTime OccurredAt);

internal sealed record PurchaseStep(Guid TenantId, Guid CompanyId, Guid OrderId, long Sequence, long Revision,
    string Status, string Content, Guid ActorId, DateTime OccurredAt);

internal sealed record PurchaseEnvelope(Guid TenantId, Guid CompanyId, Guid OrderId, string Reference, long Revision,
    string Recipient, string Digest, string Payload, Guid ActorId, DateTime OccurredAt);

public sealed partial class PurchasingDbContext
{
    private static void ConfigureOrders(ModelBuilder builder)
    {
        builder.Entity<AuthorityLevel>(row =>
        {
            Scoped(row);
            row.ToTable("authority_level", t => t.HasCheckConstraint("ck_authority_level", "revision > 0"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Revision }).HasName("pk_authority_level");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Content).HasColumnName("content");
        });
        builder.Entity<PurchaseDemand>(row =>
        {
            Supplied(row, "purchase_demand");
            row.ToTable("purchase_demand");
            row.Property(r => r.PlanId).HasColumnName("plan_id");
            row.Property(r => r.Warehouse).HasColumnName("warehouse")
                .HasComputedColumnSql("content::jsonb ->> 'Warehouse'", stored: true);
            row.Property(r => r.VariantId).HasColumnName("variant_id")
                .HasComputedColumnSql("(content::jsonb #>> '{Article,Variant,Id}')::uuid", stored: true);
            row.Property(r => r.Unit).HasColumnName("unit")
                .HasComputedColumnSql("content::jsonb ->> 'Unit'", stored: true);
            row.Property(r => r.NeededBy).HasColumnName("needed_by").HasComputedColumnSql(
                "make_date(substr(content::jsonb ->> 'NeededBy', 1, 4)::integer, " +
                "substr(content::jsonb ->> 'NeededBy', 6, 2)::integer, substr(content::jsonb ->> 'NeededBy', 9, 2)::integer)",
                stored: true);
            row.Property(r => r.Quantity).HasColumnName("quantity").HasPrecision(15, 6)
                .HasComputedColumnSql("(content::jsonb ->> 'Quantity')::numeric", stored: true);
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.VariantId, r.Warehouse })
                .HasDatabaseName("ix_demand_stock").HasFilter("warehouse IS NOT NULL");
            row.Property(r => r.Content).HasColumnName("content");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.PlanId }).IsUnique()
                .HasDatabaseName("ux_purchase_demand_plan");
        });
        builder.Entity<PurchaseOrder>(row =>
        {
            Supplied(row, "purchase_order");
            row.ToTable("purchase_order");
            row.Property(r => r.Number).HasColumnName("number").HasMaxLength(32);
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Number }).IsUnique().HasDatabaseName("ux_purchase_order_number");
        });
        builder.Entity<PurchaseOrigin>(row =>
        {
            OrderChild(row, "purchase_origin");
            row.ToTable("purchase_origin");
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.DemandId }).HasName("pk_purchase_origin");
            row.Property(r => r.DemandId).HasColumnName("demand_id");
            row.HasOne<PurchaseDemand>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.DemandId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_purchase_origin_demand");
        });
        builder.Entity<PurchaseStep>(row =>
        {
            OrderChild(row, "purchase_step");
            row.ToTable("purchase_step", t => t.HasCheckConstraint("ck_purchase_step",
                "sequence > 0 AND revision BETWEEN 1 AND sequence AND status IN " +
                "('draft','approved','uncertain','sent','confirmed','declined')"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.OrderId, r.Sequence }).HasName("pk_purchase_step");
            row.Property(r => r.Sequence).HasColumnName("sequence");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Status).HasColumnName("status").HasMaxLength(20);
            row.Property(r => r.Content).HasColumnName("content");
        });
        builder.Entity<PurchaseEnvelope>(row =>
        {
            OrderChild(row, "purchase_envelope");
            row.ToTable("purchase_envelope", t => t.HasCheckConstraint("ck_purchase_envelope",
                "revision > 0 AND length(digest) = 64 AND length(payload) > 2"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.OrderId }).HasName("pk_purchase_envelope");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Reference }).IsUnique()
                .HasDatabaseName("ux_purchase_envelope_reference");
            row.Property(r => r.Reference).HasColumnName("reference").HasMaxLength(64);
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Recipient).HasColumnName("recipient").HasMaxLength(120);
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(r => r.Payload).HasColumnName("payload");
        });
    }

    private static void Scoped<T>(EntityTypeBuilder<T> row) where T : class
    {
        row.Property<Guid>("TenantId").HasColumnName("tenant_id");
        row.Property<Guid>("CompanyId").HasColumnName("company_id");
        row.Property<Guid>("ActorId").HasColumnName("actor_id");
        row.Property<DateTime>("OccurredAt").HasColumnName("occurred_at");
    }

    private static void Supplied<T>(EntityTypeBuilder<T> row, string table) where T : class
    {
        Scoped(row);
        row.Property<Guid>("Id").HasColumnName("id");
        row.Property<Guid>("RequestId").HasColumnName("request_id");
        row.Property<Guid>("SupplierId").HasColumnName("supplier_id");
        row.HasKey("TenantId", "CompanyId", "Id").HasName("pk_" + table);
        row.HasIndex("TenantId", "CompanyId", "RequestId").IsUnique().HasDatabaseName("ux_" + table + "_request");
        row.HasOne<Supplier>().WithMany().HasForeignKey("TenantId", "SupplierId")
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_" + table + "_supplier");
    }

    private static void OrderChild<T>(EntityTypeBuilder<T> row, string table) where T : class
    {
        Scoped(row);
        row.Property<Guid>("OrderId").HasColumnName("order_id");
        row.HasOne<PurchaseOrder>().WithMany().HasForeignKey("TenantId", "CompanyId", "OrderId")
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_" + table + "_order");
    }
}
