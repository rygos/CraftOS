using Microsoft.EntityFrameworkCore;

namespace CraftOS.CRM;

internal sealed record CustomerMerge(Guid TenantId, Guid SourceId, Guid TargetId, long SourceRevision,
    long TargetRevision, Guid ActorId, DateTime OccurredAt);
internal sealed record ImportLink(Guid TenantId, string Origin, string Kind, string Reference, Guid? CustomerId,
    Guid? ContactId, Guid ActorId, DateTime ImportedAt);

internal static class ConsolidationModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<CustomerMerge>(m =>
        {
            m.ToTable("customer_merge", table =>
            {
                table.HasCheckConstraint("ck_merge_distinct", "source_id <> target_id");
                table.HasCheckConstraint("ck_merge_revisions", "source_revision > 0 AND target_revision > 0");
            });
            m.HasKey(x => new { x.TenantId, x.SourceId }).HasName("pk_customer_merge");
            m.Property(x => x.TenantId).HasColumnName("tenant_id");
            m.Property(x => x.SourceId).HasColumnName("source_id");
            m.Property(x => x.TargetId).HasColumnName("target_id");
            m.Property(x => x.SourceRevision).HasColumnName("source_revision");
            m.Property(x => x.TargetRevision).HasColumnName("target_revision");
            m.Property(x => x.ActorId).HasColumnName("actor_id");
            m.Property(x => x.OccurredAt).HasColumnName("occurred_at");
            m.HasOne<Customer>().WithMany().HasForeignKey(x => new { x.TenantId, x.SourceId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_merge_source");
            m.HasOne<Customer>().WithMany().HasForeignKey(x => new { x.TenantId, x.TargetId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_merge_target");
            m.HasIndex(x => new { x.TenantId, x.TargetId, x.SourceId }).HasDatabaseName("ix_merge_sources");
        });
        builder.Entity<ImportLink>(m =>
        {
            m.ToTable("import_link", table =>
            {
                table.HasCheckConstraint("ck_import_link_origin", "origin IN ('craftos','tooltime')");
                table.HasCheckConstraint("ck_import_link_key", "length(btrim(reference)) > 0");
                table.HasCheckConstraint("ck_import_link_type", """
                    (kind = 'customer' AND customer_id IS NOT NULL AND contact_id IS NULL) OR
                    (kind = 'contact' AND customer_id IS NULL AND contact_id IS NOT NULL)
                    """);
            });
            m.HasKey(x => new { x.TenantId, x.Origin, x.Kind, x.Reference }).HasName("pk_import_link");
            m.Property(x => x.TenantId).HasColumnName("tenant_id");
            m.Property(x => x.Origin).HasColumnName("origin").HasMaxLength(16);
            m.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(16);
            m.Property(x => x.Reference).HasColumnName("reference").HasMaxLength(120);
            m.Property(x => x.CustomerId).HasColumnName("customer_id");
            m.Property(x => x.ContactId).HasColumnName("contact_id");
            m.Property(x => x.ActorId).HasColumnName("actor_id");
            m.Property(x => x.ImportedAt).HasColumnName("imported_at");
            m.HasOne<Customer>().WithMany().HasForeignKey(x => new { x.TenantId, x.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_import_link_customer");
            m.HasOne<Contact>().WithMany().HasForeignKey(x => new { x.TenantId, x.ContactId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_import_link_contact");
        });
    }
}
