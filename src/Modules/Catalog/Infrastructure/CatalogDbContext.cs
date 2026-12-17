using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.Catalog;

internal sealed record Manufacturer(Guid TenantId, Guid Id, string Number, string Name);
internal sealed record ArticleGroup(Guid TenantId, Guid Id, string Number, string Name);
internal sealed record Feature(Guid TenantId, Guid Id, Guid GroupId, string Code, string Name, string Kind);
internal sealed record Product(Guid TenantId, Guid Id, string Number, string Name, Guid ManufacturerId,
    string MakerNumber, Guid GroupId, long Revision);
internal sealed record SupplierNumber(Guid TenantId, string Supplier, string Number, Guid ProductId);
internal sealed record FeatureValue(Guid TenantId, Guid ProductId, Guid GroupId, Guid FeatureId, string Value);
internal sealed record Variant(Guid TenantId, Guid Id, Guid ProductId, string Code, string Name, bool Retired);
internal sealed record Substitute(Guid TenantId, Guid VariantId, Guid TargetId, string Kind, Guid ActorId, DateTime OccurredAt);
internal sealed record TrackingLabel(Guid TenantId, Guid Id, Guid VariantId, string Barcode, string Qr,
    string? Batch, string? Serial, Guid ActorId, DateTime OccurredAt);
internal sealed record CatalogChange(Guid TenantId, Guid SubjectId, long Revision, string Action, Guid ActorId, DateTime OccurredAt);

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "catalog"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "catalog"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("catalog");
        PricingModel.Configure(builder);
        AssemblyModel.Configure(builder);
        builder.Entity<Manufacturer>(table =>
        {
            table.ToTable("manufacturer", t =>
            {
                t.HasCheckConstraint("ck_manufacturer_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_manufacturer");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.Number).HasColumnName("number").HasMaxLength(48);
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(160);
            table.HasIndex(c => new { c.TenantId, c.Number }).IsUnique()
                .HasDatabaseName("ux_manufacturer_number");
        });
        builder.Entity<ArticleGroup>(table =>
        {
            table.ToTable("article_group", t =>
            {
                t.HasCheckConstraint("ck_article_group_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_article_group");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.Number).HasColumnName("number").HasMaxLength(48);
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(160);
            table.HasIndex(c => new { c.TenantId, c.Number }).IsUnique()
                .HasDatabaseName("ux_article_group_number");
        });
        builder.Entity<Feature>(table =>
        {
            table.ToTable("feature", t =>
            {
                t.HasCheckConstraint("ck_feature_kind", "kind IN ('text','decimal','boolean')");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_feature");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.GroupId).HasColumnName("group_id");
            table.Property(c => c.Code).HasColumnName("code").HasMaxLength(48);
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(80);
            table.Property(c => c.Kind).HasColumnName("kind").HasMaxLength(12);
            table.HasOne<ArticleGroup>().WithMany().HasForeignKey(c => new { c.TenantId, c.GroupId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_feature_group");
            table.HasIndex(c => new { c.TenantId, c.GroupId, c.Code }).IsUnique()
                .HasDatabaseName("ux_feature_code");
        });
        builder.Entity<Product>(table =>
        {
            table.ToTable("product", t =>
            {
                t.HasCheckConstraint("ck_product_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
                t.HasCheckConstraint("ck_product_revision", "revision > 0");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_product");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.Number).HasColumnName("number").HasMaxLength(48);
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(160);
            table.Property(c => c.ManufacturerId).HasColumnName("manufacturer_id");
            table.Property(c => c.MakerNumber).HasColumnName("maker_number").HasMaxLength(48);
            table.Property(c => c.GroupId).HasColumnName("group_id");
            table.Property(c => c.Revision).HasColumnName("revision").IsConcurrencyToken();
            table.HasOne<Manufacturer>().WithMany().HasForeignKey(c => new { c.TenantId, c.ManufacturerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_product_manufacturer");
            table.HasOne<ArticleGroup>().WithMany().HasForeignKey(c => new { c.TenantId, c.GroupId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_product_group");
            table.HasIndex(c => new { c.TenantId, c.Number }).IsUnique()
                .HasDatabaseName("ux_product_number");
            table.HasIndex(c => new { c.TenantId, c.ManufacturerId, c.MakerNumber }).IsUnique()
                .HasDatabaseName("ux_product_maker");
            table.HasIndex(c => new { c.TenantId, c.GroupId, c.Id })
                .HasDatabaseName("ix_product_group");
        });
        builder.Entity<SupplierNumber>(table =>
        {
            table.ToTable("supplier_number");
            table.HasKey(c => new { c.TenantId, c.Supplier, c.Number }).HasName("pk_supplier_number");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Supplier).HasColumnName("supplier").HasMaxLength(48);
            table.Property(c => c.Number).HasColumnName("number").HasMaxLength(48);
            table.Property(c => c.ProductId).HasColumnName("product_id");
            table.HasOne<Product>().WithMany().HasForeignKey(c => new { c.TenantId, c.ProductId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_supplier_number_product");
            table.HasIndex(c => new { c.TenantId, c.ProductId, c.Supplier }).IsUnique()
                .HasDatabaseName("ux_supplier_number_product");
        });
        builder.Entity<FeatureValue>(table =>
        {
            table.ToTable("feature_value", t =>
            {
                t.HasCheckConstraint("ck_feature_value_filled", "length(btrim(value)) > 0");
            });
            table.HasKey(c => new { c.TenantId, c.ProductId, c.FeatureId }).HasName("pk_feature_value");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.ProductId).HasColumnName("product_id");
            table.Property(c => c.GroupId).HasColumnName("group_id");
            table.Property(c => c.FeatureId).HasColumnName("feature_id");
            table.Property(c => c.Value).HasColumnName("value").HasMaxLength(300);
            table.HasOne<Product>().WithMany().HasForeignKey(c => new { c.TenantId, c.GroupId, c.ProductId })
                .HasPrincipalKey(c => new { c.TenantId, c.GroupId, c.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_feature_value_product");
            table.HasOne<Feature>().WithMany().HasForeignKey(c => new { c.TenantId, c.GroupId, c.FeatureId })
                .HasPrincipalKey(c => new { c.TenantId, c.GroupId, c.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_feature_value_feature");
        });
        builder.Entity<Variant>(table =>
        {
            table.ToTable("variant");
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_variant");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.ProductId).HasColumnName("product_id");
            table.Property(c => c.Code).HasColumnName("code").HasMaxLength(48);
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(160);
            table.Property(c => c.Retired).HasColumnName("retired");
            table.HasOne<Product>().WithMany().HasForeignKey(c => new { c.TenantId, c.ProductId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_variant_product");
            table.HasIndex(c => new { c.TenantId, c.ProductId, c.Code }).IsUnique()
                .HasDatabaseName("ux_variant_code");
        });
        builder.Entity<Substitute>(table =>
        {
            table.ToTable("substitute", t =>
            {
                t.HasCheckConstraint("ck_substitute_direct", "variant_id <> target_id");
                t.HasCheckConstraint("ck_substitute_kind", "kind IN ('alternative','replacement')");
            });
            table.HasKey(c => new { c.TenantId, c.VariantId, c.TargetId }).HasName("pk_substitute");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.VariantId).HasColumnName("variant_id");
            table.Property(c => c.TargetId).HasColumnName("target_id");
            table.Property(c => c.Kind).HasColumnName("kind").HasMaxLength(16);
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<Variant>().WithMany().HasForeignKey(c => new { c.TenantId, c.VariantId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_substitute_variant");
            table.HasOne<Variant>().WithMany().HasForeignKey(c => new { c.TenantId, c.TargetId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_substitute_target");
            table.HasIndex(c => new { c.TenantId, c.VariantId }).IsUnique()
                .HasFilter("kind = 'replacement'").HasDatabaseName("ux_substitute_replacement");
        });
        builder.Entity<TrackingLabel>(table =>
        {
            table.ToTable("tracking_label", t =>
            {
                t.HasCheckConstraint("ck_tracking_label_codes", "length(btrim(barcode)) > 0 AND length(btrim(qr)) > 0");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_tracking_label");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.VariantId).HasColumnName("variant_id");
            table.Property(c => c.Barcode).HasColumnName("barcode").HasMaxLength(96);
            table.Property(c => c.Qr).HasColumnName("qr").HasMaxLength(200);
            table.Property(c => c.Batch).HasColumnName("batch").HasMaxLength(64);
            table.Property(c => c.Serial).HasColumnName("serial").HasMaxLength(64);
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<Variant>().WithMany().HasForeignKey(c => new { c.TenantId, c.VariantId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_tracking_label_variant");
            table.HasIndex(c => new { c.TenantId, c.Barcode }).IsUnique()
                .HasDatabaseName("ux_tracking_label_barcode");
            table.HasIndex(c => new { c.TenantId, c.Qr }).IsUnique()
                .HasDatabaseName("ux_tracking_label_qr");
            table.HasIndex(c => new { c.TenantId, c.VariantId, c.Serial }).IsUnique()
                .HasFilter("serial IS NOT NULL").HasDatabaseName("ux_tracking_label_serial");
        });
        builder.Entity<CatalogChange>(table =>
        {
            table.ToTable("change_log", t =>
            {
                t.HasCheckConstraint("ck_change_log_revision", "revision >= 1");
            });
            table.HasKey(c => new { c.TenantId, c.SubjectId, c.Revision }).HasName("pk_change_log");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.SubjectId).HasColumnName("subject_id");
            table.Property(c => c.Revision).HasColumnName("revision");
            table.Property(c => c.Action).HasColumnName("action").HasMaxLength(40);
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
        });
    }
}

public sealed class CatalogDesignTimeFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>();
        CatalogDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new CatalogDbContext(options.Options);
    }
}
