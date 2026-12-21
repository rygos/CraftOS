using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CraftOS.Purchasing.Infrastructure;

internal sealed record Supplier(Guid TenantId, Guid Id, string Number, Guid ActorId, DateTime OccurredAt);
internal sealed record SupplierRevision(Guid TenantId, Guid SupplierId, long Revision, string Name, string City,
    bool Active, string Content, Guid ActorId, DateTime OccurredAt);
internal sealed record SupplierReview(Guid TenantId, Guid CompanyId, Guid SupplierId, long Revision,
    string Content, Guid ActorId, DateTime OccurredAt);
internal sealed record SupplierContract(Guid TenantId, Guid CompanyId, Guid SupplierId, string Reference, long Revision,
    string Content, Guid ActorId, DateTime OccurredAt);

public sealed partial class PurchasingDbContext(DbContextOptions<PurchasingDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "purchasing"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "purchasing"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("purchasing");
        ConfigureOrders(builder);
        ConfigureGoods(builder);
        ConfigureClaims(builder);
        ConfigureMatches(builder);
        builder.Entity<Supplier>(row =>
        {
            row.ToTable("supplier", t => t.HasCheckConstraint("ck_supplier_number", "number ~ '^[A-Z0-9][A-Z0-9._/-]*$'"));
            row.HasKey(r => new { r.TenantId, r.Id }).HasName("pk_supplier");
            row.HasIndex(r => new { r.TenantId, r.Number }).IsUnique().HasDatabaseName("ux_supplier_number");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Number).HasColumnName("number").HasMaxLength(48);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<SupplierRevision>(row =>
        {
            Revision(row, "supplier_revision");
            row.HasKey(r => new { r.TenantId, r.SupplierId, r.Revision }).HasName("pk_supplier_revision");
            row.Property(r => r.Name).HasColumnName("name").HasMaxLength(140);
            row.Property(r => r.City).HasColumnName("city").HasMaxLength(100);
            row.Property(r => r.Active).HasColumnName("active");
        });
        builder.Entity<SupplierReview>(row =>
        {
            Revision(row, "supplier_review");
            row.HasKey(r => new { r.TenantId, r.SupplierId, r.CompanyId, r.Revision }).HasName("pk_supplier_review");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
        });
        builder.Entity<SupplierContract>(row =>
        {
            Revision(row, "supplier_contract");
            row.HasKey(r => new { r.TenantId, r.SupplierId, r.CompanyId, r.Reference, r.Revision })
                .HasName("pk_supplier_contract");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Reference).HasColumnName("reference").HasMaxLength(48);
        });
    }

    private static void Revision<T>(EntityTypeBuilder<T> row, string table) where T : class
    {
        row.ToTable(table, t => t.HasCheckConstraint("ck_" + table, "revision > 0 AND length(content) > 2"));
        row.Property<Guid>(nameof(SupplierRevision.TenantId)).HasColumnName("tenant_id");
        row.Property<Guid>(nameof(SupplierRevision.SupplierId)).HasColumnName("supplier_id");
        row.Property<long>(nameof(SupplierRevision.Revision)).HasColumnName("revision");
        row.Property<string>(nameof(SupplierRevision.Content)).HasColumnName("content");
        row.Property<Guid>(nameof(SupplierRevision.ActorId)).HasColumnName("actor_id");
        row.Property<DateTime>(nameof(SupplierRevision.OccurredAt)).HasColumnName("occurred_at");
        row.HasOne<Supplier>().WithMany().HasForeignKey(nameof(SupplierRevision.TenantId), nameof(SupplierRevision.SupplierId))
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_" + table + "_supplier");
    }
}

public sealed class PurchasingDesignTimeFactory : IDesignTimeDbContextFactory<PurchasingDbContext>
{
    public PurchasingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PurchasingDbContext>();
        PurchasingDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new PurchasingDbContext(options.Options);
    }
}
