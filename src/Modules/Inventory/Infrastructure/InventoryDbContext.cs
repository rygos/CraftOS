using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CraftOS.Inventory.Infrastructure;

internal sealed record StockAccount(Guid TenantId, Guid CompanyId, Guid Id, Guid RequestId, string Warehouse,
    Guid ProductId, Guid VariantId, string Number, string Name, string Variant, string Unit,
    Guid ActorId, DateTime OccurredAt);

internal sealed record StockPolicy(Guid TenantId, Guid CompanyId, Guid AccountId, long Revision,
    decimal Minimum, decimal Reorder, decimal Target, bool Enabled, string Reason, Guid ActorId, DateTime OccurredAt);

internal sealed record StockEntry(Guid TenantId, Guid CompanyId, Guid AccountId, long Sequence, Guid RequestId,
    decimal Delta, string Reason, Guid ActorId, DateTime OccurredAt,
    Guid? PlaceId = null, string? Kind = null, Guid? SupplierId = null, string? SupplierNumber = null,
    string? SupplierName = null, long? SafetyRevision = null, long? PermitRevision = null,
    string? Action = null, string? Serial = null, string? Batch = null, Guid? OriginVariant = null,
    Guid? RelatedAccount = null, long? RelatedSequence = null, string? Digest = null, string? Layers = null);

public sealed partial class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "inventory"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "inventory"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("inventory");
        StorageModel(builder);
        MovementModel(builder);
        CountModel(builder);
        builder.Entity<StockAccount>(row =>
        {
            Scoped(row);
            row.ToTable("stock_account", t => t.HasCheckConstraint("ck_stock_account",
                "warehouse ~ '^[A-Z0-9][A-Z0-9._/-]*$' AND length(unit) > 0"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id }).HasName("pk_stock_account");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.RequestId }).IsUnique().HasDatabaseName("ux_account_request");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Warehouse, r.VariantId }).IsUnique()
                .HasDatabaseName("ux_account_variant");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.Warehouse).HasColumnName("warehouse").HasMaxLength(48);
            row.Property(r => r.ProductId).HasColumnName("product_id");
            row.Property(r => r.VariantId).HasColumnName("variant_id");
            row.Property(r => r.Number).HasColumnName("number").HasMaxLength(48);
            row.Property(r => r.Name).HasColumnName("name");
            row.Property(r => r.Variant).HasColumnName("variant");
            row.Property(r => r.Unit).HasColumnName("unit").HasMaxLength(16);
        });
        builder.Entity<StockPolicy>(row =>
        {
            ForAccount(row, "stock_policy");
            row.ToTable("stock_policy", t => t.HasCheckConstraint("ck_stock_policy",
                "revision > 0 AND minimum >= 0 AND minimum <= reorder AND reorder < target AND target <= 999999999.999999"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.AccountId, r.Revision }).HasName("pk_stock_policy");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Minimum).HasColumnName("minimum").HasPrecision(15, 6);
            row.Property(r => r.Reorder).HasColumnName("reorder").HasPrecision(15, 6);
            row.Property(r => r.Target).HasColumnName("target").HasPrecision(15, 6);
            row.Property(r => r.Enabled).HasColumnName("enabled");
        });
        builder.Entity<StockEntry>(row =>
        {
            ForAccount(row, "stock_entry");
            row.ToTable("stock_entry", t => t.HasCheckConstraint("ck_stock_entry",
                "sequence > 0 AND delta <> 0 AND abs(delta) <= 999999999.999999"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.AccountId, r.Sequence }).HasName("pk_stock_entry");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.RequestId }).IsUnique().HasDatabaseName("ux_entry_request");
            row.Property(r => r.Sequence).HasColumnName("sequence");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.Delta).HasColumnName("delta").HasPrecision(15, 6);
        });
    }

    private static void Scoped<T>(EntityTypeBuilder<T> row) where T : class
    {
        row.Property<Guid>(nameof(StockAccount.TenantId)).HasColumnName("tenant_id");
        row.Property<Guid>(nameof(StockAccount.CompanyId)).HasColumnName("company_id");
        row.Property<Guid>(nameof(StockAccount.ActorId)).HasColumnName("actor_id");
        row.Property<DateTime>(nameof(StockAccount.OccurredAt)).HasColumnName("occurred_at");
    }

    private static void ForAccount<T>(EntityTypeBuilder<T> row, string table) where T : class
    {
        Scoped(row);
        row.Property<string>(nameof(StockEntry.Reason)).HasColumnName("reason").HasMaxLength(300);
        row.Property<Guid>(nameof(StockEntry.AccountId)).HasColumnName("account_id");
        row.HasOne<StockAccount>().WithMany().HasForeignKey(nameof(StockEntry.TenantId),
            nameof(StockEntry.CompanyId), nameof(StockEntry.AccountId))
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_" + table + "_account");
    }
}

public sealed class InventoryDesignTimeFactory : IDesignTimeDbContextFactory<InventoryDbContext>
{
    public InventoryDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>();
        InventoryDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new InventoryDbContext(options.Options);
    }
}
