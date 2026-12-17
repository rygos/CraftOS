using Microsoft.EntityFrameworkCore;

namespace CraftOS.Catalog;

internal sealed record AssemblyHead(Guid TenantId, Guid Id, string Number, string Unit, string Kind,
    Guid? VariantId, Guid ActorId, DateTime OccurredAt);
internal sealed record AssemblyVersion(Guid TenantId, Guid Id, Guid AssemblyId, long Revision,
    string Name, string Reason, string Rule, Guid ActorId, DateTime OccurredAt);
internal sealed record AssemblyPart(Guid TenantId, Guid EditionId, int Position, decimal Quantity,
    Guid? VariantId, string? Pack, Guid? ChildEditionId);
internal sealed record TimeSample(Guid TenantId, Guid EditionId, int Position, decimal Quantity, decimal Minutes);

internal static class AssemblyModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<AssemblyHead>(table =>
        {
            table.ToTable("assembly_head", t =>
            {
                t.HasCheckConstraint("ck_assembly_head_kind", "kind IN ('kit','package','service')");
                t.HasCheckConstraint("ck_assembly_head_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
                t.HasCheckConstraint("ck_assembly_head_unit", "unit ~ '^[A-Z0-9][A-Z0-9_./-]{0,15}$'");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_assembly_head");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.Number).HasColumnName("number").HasMaxLength(48);
            table.Property(c => c.Unit).HasColumnName("unit").HasMaxLength(16);
            table.Property(c => c.Kind).HasColumnName("kind").HasMaxLength(8);
            table.Property(c => c.VariantId).HasColumnName("variant_id");
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasIndex(c => new { c.TenantId, c.Number }).IsUnique().HasDatabaseName("ux_assembly_head_number");
            table.HasOne<PriceBasis>().WithMany().HasForeignKey(c => new { c.TenantId, c.VariantId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assembly_head_basis");
        });
        builder.Entity<AssemblyVersion>(table =>
        {
            table.ToTable("assembly_version", t =>
            {
                t.HasCheckConstraint("ck_assembly_version_revision", "revision >= 1");
                t.HasCheckConstraint("ck_assembly_version_rule", "rule = 'assembly-v1'");
                t.HasCheckConstraint("ck_assembly_version_fields", "length(btrim(name)) > 0 AND length(btrim(reason)) > 0");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_assembly_version");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.AssemblyId).HasColumnName("assembly_id");
            table.Property(c => c.Revision).HasColumnName("revision");
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(160);
            table.Property(c => c.Reason).HasColumnName("reason").HasMaxLength(160);
            table.Property(c => c.Rule).HasColumnName("rule").HasMaxLength(24);
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<AssemblyHead>().WithMany().HasForeignKey(c => new { c.TenantId, c.AssemblyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assembly_version_head");
            table.HasIndex(c => new { c.TenantId, c.AssemblyId, c.Revision }).IsUnique()
                .HasDatabaseName("ux_assembly_version_revision");
        });
        builder.Entity<AssemblyPart>(table =>
        {
            table.ToTable("assembly_part", t =>
            {
                t.HasCheckConstraint("ck_assembly_part_position", "position BETWEEN 1 AND 100");
                t.HasCheckConstraint("ck_assembly_part_quantity", "quantity > 0 AND quantity < 1000000");
                t.HasCheckConstraint("ck_assembly_part_source",
                    "(variant_id IS NOT NULL AND pack IS NOT NULL AND child_edition_id IS NULL) OR " +
                    "(variant_id IS NULL AND pack IS NULL AND child_edition_id IS NOT NULL AND child_edition_id <> edition_id)");
            });
            table.HasKey(c => new { c.TenantId, c.EditionId, c.Position }).HasName("pk_assembly_part");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.EditionId).HasColumnName("edition_id");
            table.Property(c => c.Position).HasColumnName("position");
            table.Property(c => c.Quantity).HasColumnName("quantity").HasPrecision(12, 6);
            table.Property(c => c.VariantId).HasColumnName("variant_id");
            table.Property(c => c.Pack).HasColumnName("pack").HasMaxLength(16);
            table.Property(c => c.ChildEditionId).HasColumnName("child_edition_id");
            table.HasOne<AssemblyVersion>().WithMany().HasForeignKey(c => new { c.TenantId, c.EditionId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assembly_part_parent");
            table.HasOne<AssemblyVersion>().WithMany().HasForeignKey(c => new { c.TenantId, c.ChildEditionId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assembly_part_child");
            table.HasOne<PackUnit>().WithMany().HasForeignKey(c => new { c.TenantId, c.VariantId, c.Pack })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assembly_part_pack");
        });
        builder.Entity<TimeSample>(table =>
        {
            table.ToTable("time_sample", t =>
            {
                t.HasCheckConstraint("ck_time_sample_position", "position BETWEEN 1 AND 50");
                t.HasCheckConstraint("ck_time_sample_quantity", "quantity > 0 AND quantity < 1000000");
                t.HasCheckConstraint("ck_time_sample_minutes", "minutes > 0 AND minutes < 1000000");
            });
            table.HasKey(c => new { c.TenantId, c.EditionId, c.Position }).HasName("pk_time_sample");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.EditionId).HasColumnName("edition_id");
            table.Property(c => c.Position).HasColumnName("position");
            table.Property(c => c.Quantity).HasColumnName("quantity").HasPrecision(12, 6);
            table.Property(c => c.Minutes).HasColumnName("minutes").HasPrecision(10, 4);
            table.HasOne<AssemblyVersion>().WithMany().HasForeignKey(c => new { c.TenantId, c.EditionId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_time_sample_version");
        });
    }
}
