using Microsoft.EntityFrameworkCore;

namespace CraftOS.CRM;

internal sealed record Estate(Guid TenantId, Guid Id, Guid CustomerId, string Number, string Name, long Revision, bool Archived);
internal sealed record StructureNode(Guid TenantId, Guid Id, Guid PropertyId, Guid? ParentId, string Kind, string Name, string NameKey);
internal sealed record PropertyAssignment(Guid TenantId, Guid Id, Guid PropertyId, string Role, Guid CustomerId,
    DateOnly Since, DateOnly? Until);

internal static class PropertyModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<Estate>(table =>
        {
            table.ToTable("property", t =>
            {
                t.HasCheckConstraint("ck_property_number", "number ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'");
                t.HasCheckConstraint("ck_property_fields", "length(btrim(name)) > 0 AND revision >= 1");
            });
            table.HasKey(p => new { p.TenantId, p.Id }).HasName("pk_property");
            table.HasOne<Customer>().WithMany().HasForeignKey(p => new { p.TenantId, p.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_property_customer");
            table.Property(p => p.TenantId).HasColumnName("tenant_id");
            table.Property(p => p.Id).HasColumnName("id");
            table.Property(p => p.CustomerId).HasColumnName("customer_id");
            table.Property(p => p.Number).HasColumnName("number").HasMaxLength(32);
            table.Property(p => p.Name).HasColumnName("name").HasMaxLength(160);
            table.Property(p => p.Revision).HasColumnName("revision").IsConcurrencyToken();
            table.Property(p => p.Archived).HasColumnName("archived");
            table.HasIndex(p => new { p.TenantId, p.Number }).IsUnique().HasDatabaseName("uq_property_number");
            table.HasIndex(p => new { p.TenantId, p.CustomerId, p.Archived, p.Id }).HasDatabaseName("ix_property_customer");
        });
        builder.Entity<StructureNode>(table =>
        {
            table.ToTable("structure_node", t =>
            {
                t.HasCheckConstraint("ck_node_parent", "(kind = 'building' AND parent_id IS NULL) OR " +
                    "(kind IN ('floor','room') AND parent_id IS NOT NULL AND parent_id <> id)");
                t.HasCheckConstraint("ck_node_name", "length(btrim(name)) > 0 AND length(btrim(name_key)) > 0");
            });
            table.HasKey(n => new { n.TenantId, n.Id }).HasName("pk_structure_node");
            table.HasAlternateKey(n => new { n.TenantId, n.PropertyId, n.Id }).HasName("uq_structure_node_scope");
            table.HasOne<Estate>().WithMany().HasForeignKey(n => new { n.TenantId, n.PropertyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_node_property");
            table.HasOne<StructureNode>().WithMany().HasForeignKey(n => new { n.TenantId, n.PropertyId, n.ParentId })
                .HasPrincipalKey(n => new { n.TenantId, n.PropertyId, n.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_node_parent");
            table.Property(n => n.TenantId).HasColumnName("tenant_id");
            table.Property(n => n.Id).HasColumnName("id");
            table.Property(n => n.PropertyId).HasColumnName("property_id");
            table.Property(n => n.ParentId).HasColumnName("parent_id");
            table.Property(n => n.Kind).HasColumnName("kind").HasMaxLength(12);
            table.Property(n => n.Name).HasColumnName("name").HasMaxLength(160);
            table.Property(n => n.NameKey).HasColumnName("name_key").HasMaxLength(320);
            table.HasIndex(n => new { n.TenantId, n.PropertyId, n.ParentId, n.NameKey }).IsUnique()
                .HasDatabaseName("uq_node_sibling");
            table.HasIndex(n => new { n.TenantId, n.PropertyId, n.NameKey }).IsUnique().HasFilter("parent_id IS NULL")
                .HasDatabaseName("uq_node_root");
        });
        builder.Entity<PropertyAssignment>(table =>
        {
            table.ToTable("property_assignment", t =>
            {
                t.HasCheckConstraint("ck_assignment_role", "role IN ('owner','tenant','manager')");
                t.HasCheckConstraint("ck_assignment_range", "until IS NULL OR since < until");
            });
            table.HasKey(a => new { a.TenantId, a.Id }).HasName("pk_property_assignment");
            table.HasOne<Estate>().WithMany().HasForeignKey(a => new { a.TenantId, a.PropertyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assignment_property");
            table.HasOne<Customer>().WithMany().HasForeignKey(a => new { a.TenantId, a.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assignment_customer");
            table.Property(a => a.TenantId).HasColumnName("tenant_id");
            table.Property(a => a.Id).HasColumnName("id");
            table.Property(a => a.PropertyId).HasColumnName("property_id");
            table.Property(a => a.CustomerId).HasColumnName("customer_id");
            table.Property(a => a.Role).HasColumnName("role").HasMaxLength(12);
            table.Property(a => a.Since).HasColumnName("since");
            table.Property(a => a.Until).HasColumnName("until");
            table.HasIndex(a => new { a.TenantId, a.PropertyId, a.Role }).IsUnique().HasFilter("until IS NULL")
                .HasDatabaseName("uq_assignment_current");
            table.HasIndex(a => new { a.TenantId, a.PropertyId, a.Role, a.Since }).IsUnique()
                .HasDatabaseName("uq_assignment_start");
            table.HasIndex(a => new { a.TenantId, a.CustomerId }).HasDatabaseName("ix_assignment_customer");
        });
    }
}
