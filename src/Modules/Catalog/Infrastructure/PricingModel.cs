using Microsoft.EntityFrameworkCore;

namespace CraftOS.Catalog;

internal sealed record PriceBasis(Guid TenantId, Guid VariantId, string Unit, string Currency, Guid ActorId, DateTime OccurredAt);
internal sealed record PackUnit(Guid TenantId, Guid VariantId, string Code, decimal Factor, Guid ActorId, DateTime OccurredAt);
internal sealed record PriceImport(Guid TenantId, Guid Id, string Supplier, string Digest, Guid ActorId, DateTime OccurredAt);
internal sealed record PriceEdition(Guid TenantId, Guid Id, Guid VariantId, string Kind, string Supplier, long Revision,
    DateOnly ValidFrom, string Pack, int Quantity, decimal Amount, decimal Discount, string Rule, string Reason,
    Guid? ImportId, Guid ActorId, DateTime OccurredAt);

internal static class PricingModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<PriceBasis>(table =>
        {
            table.ToTable("price_basis", t =>
            {
                t.HasCheckConstraint("ck_price_basis_currency", "currency IN ('EUR','CHF','USD','GBP')");
                t.HasCheckConstraint("ck_price_basis_unit", "unit ~ '^[A-Z0-9][A-Z0-9_./-]{0,15}$'");
            });
            table.HasKey(c => new { c.TenantId, c.VariantId }).HasName("pk_price_basis");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.VariantId).HasColumnName("variant_id");
            table.Property(c => c.Unit).HasColumnName("unit").HasMaxLength(16);
            table.Property(c => c.Currency).HasColumnName("currency").HasMaxLength(3);
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<Variant>().WithMany().HasForeignKey(c => new { c.TenantId, c.VariantId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_price_basis_variant");
        });
        builder.Entity<PackUnit>(table =>
        {
            table.ToTable("pack_unit", t =>
            {
                t.HasCheckConstraint("ck_pack_unit_code", "code ~ '^[A-Z0-9][A-Z0-9_./-]{0,15}$'");
                t.HasCheckConstraint("ck_pack_unit_factor", "factor > 0 AND factor < 1000000");
            });
            table.HasKey(c => new { c.TenantId, c.VariantId, c.Code }).HasName("pk_pack_unit");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.VariantId).HasColumnName("variant_id");
            table.Property(c => c.Code).HasColumnName("code").HasMaxLength(16);
            table.Property(c => c.Factor).HasColumnName("factor").HasPrecision(12, 6);
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<PriceBasis>().WithMany().HasForeignKey(c => new { c.TenantId, c.VariantId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_pack_unit_basis");
        });
        builder.Entity<PriceImport>(table =>
        {
            table.ToTable("price_import", t =>
                t.HasCheckConstraint("ck_price_import_supplier", "length(btrim(supplier)) > 0"));
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_price_import");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.Supplier).HasColumnName("supplier").HasMaxLength(48);
            table.Property(c => c.Digest).HasColumnName("digest").HasMaxLength(64);
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<PriceEdition>(table =>
        {
            table.ToTable("price_edition", t =>
            {
                t.HasCheckConstraint("ck_price_edition_series",
                    "(kind = 'sale' AND supplier = '' AND import_id IS NULL) OR (kind = 'purchase' AND length(btrim(supplier)) > 0)");
                t.HasCheckConstraint("ck_price_edition_revision", "revision >= 1");
                t.HasCheckConstraint("ck_price_edition_quantity", "quantity BETWEEN 1 AND 1000000");
                t.HasCheckConstraint("ck_price_edition_amount", "amount > 0 AND amount < 100000000");
                t.HasCheckConstraint("ck_price_edition_discount", "discount >= 0 AND discount < 100");
                t.HasCheckConstraint("ck_price_edition_rule", "rule = 'net-pack-v1'");
                t.HasCheckConstraint("ck_price_edition_reason", "length(btrim(reason)) > 0");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_price_edition");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.VariantId).HasColumnName("variant_id");
            table.Property(c => c.Kind).HasColumnName("kind").HasMaxLength(8);
            table.Property(c => c.Supplier).HasColumnName("supplier").HasMaxLength(48);
            table.Property(c => c.Revision).HasColumnName("revision");
            table.Property(c => c.ValidFrom).HasColumnName("valid_from");
            table.Property(c => c.Pack).HasColumnName("pack").HasMaxLength(16);
            table.Property(c => c.Quantity).HasColumnName("quantity");
            table.Property(c => c.Amount).HasColumnName("amount").HasPrecision(12, 4);
            table.Property(c => c.Discount).HasColumnName("discount").HasPrecision(4, 2);
            table.Property(c => c.Rule).HasColumnName("rule").HasMaxLength(32);
            table.Property(c => c.Reason).HasColumnName("reason").HasMaxLength(160);
            table.Property(c => c.ImportId).HasColumnName("import_id");
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<PackUnit>().WithMany().HasForeignKey(c => new { c.TenantId, c.VariantId, c.Pack })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_price_edition_pack");
            table.HasOne<PriceImport>().WithMany().HasForeignKey(c => new { c.TenantId, c.ImportId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_price_edition_import");
            table.HasIndex(c => new { c.TenantId, c.VariantId, c.Kind, c.Supplier, c.Revision })
                .IsUnique().HasDatabaseName("ux_price_edition_revision");
            table.HasIndex(c => new { c.TenantId, c.VariantId, c.Kind, c.Supplier, c.ValidFrom, c.Revision })
                .IsDescending(false, false, false, false, true, true).HasDatabaseName("ix_price_edition_effective");
            table.HasIndex(c => new { c.TenantId, c.ImportId, c.VariantId })
                .IsUnique().HasFilter("import_id IS NOT NULL").HasDatabaseName("ux_price_edition_batch");
        });
    }
}
