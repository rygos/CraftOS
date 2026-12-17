using Microsoft.EntityFrameworkCore;

namespace CraftOS.Documents;

internal sealed record DocumentRecord(Guid TenantId, Guid Id, Guid CustomerId, Guid? PropertyId, Guid? ProjectId,
    Guid? EquipmentId, Guid ActorId, Guid OwnerMembershipId, bool Team, string Title, DateTime CreatedAt,
    long Revision, string? Category, DateOnly? DocumentDate, Guid? ResponsibleId, DateOnly? DueOn,
    DateTime? CompletedAt, bool Incoming = false);
internal sealed record StoredVersion(Guid TenantId, Guid Id, Guid DocumentId, long Version, string FileName,
    string Format, int Size, string Digest, string State, DateTime? CheckedAt, Guid ActorId, DateTime CreatedAt,
    Guid? ParentId = null, string? Reason = null);
internal sealed record RecognizedText(Guid TenantId, Guid VersionId, string Digest, string Content,
    int Confidence, int Pages, string Engine, DateTime CreatedAt, Guid ActorId);
internal sealed record Quarantine(Guid TenantId, Guid VersionId, byte[]? Content);
internal sealed record FileIndex(Guid TenantId, Guid VersionId, string Subject, DateTime ReleasedAt);
internal sealed record ReviewNotice(Guid TenantId, Guid Id, Guid DocumentId, long Revision, Guid ResponsibleId,
    DateOnly DueOn);

internal static class DocumentModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<DocumentRecord>(t =>
        {
            t.ToTable("document_record", checks =>
            {
                checks.HasCheckConstraint("ck_document_record_equipment", "equipment_id IS NULL OR property_id IS NOT NULL");
                checks.HasCheckConstraint("ck_document_record_revision", "revision >= 1");
                checks.HasCheckConstraint("ck_document_record_title", "length(btrim(title)) > 0");
                checks.HasCheckConstraint("ck_document_record_review", """
                    (category IS NULL AND document_date IS NULL AND responsible_id IS NULL AND due_on IS NULL AND completed_at IS NULL)
                    OR (category IS NOT NULL AND category IN ('invoice','contract','report') AND document_date IS NOT NULL
                        AND responsible_id IS NOT NULL AND due_on IS NOT NULL AND due_on >= document_date)
                    """);
            });
            t.HasKey(r => new { r.TenantId, r.Id }).HasName("pk_document_record");
            t.Property(r => r.TenantId).HasColumnName("tenant_id");
            t.Property(r => r.Id).HasColumnName("id");
            t.Property(r => r.CustomerId).HasColumnName("customer_id");
            t.Property(r => r.PropertyId).HasColumnName("property_id");
            t.Property(r => r.ProjectId).HasColumnName("project_id");
            t.Property(r => r.EquipmentId).HasColumnName("equipment_id");
            t.Property(r => r.ActorId).HasColumnName("actor_id");
            t.Property(r => r.OwnerMembershipId).HasColumnName("owner_membership_id");
            t.Property(r => r.Team).HasColumnName("team");
            t.Property(r => r.Title).HasColumnName("title").HasMaxLength(160);
            t.Property(r => r.CreatedAt).HasColumnName("created_at");
            t.Property(r => r.Revision).HasColumnName("revision").IsConcurrencyToken();
            t.Property(r => r.Category).HasColumnName("category").HasMaxLength(16);
            t.Property(r => r.DocumentDate).HasColumnName("document_date");
            t.Property(r => r.ResponsibleId).HasColumnName("responsible_id");
            t.Property(r => r.DueOn).HasColumnName("due_on");
            t.Property(r => r.CompletedAt).HasColumnName("completed_at");
            t.Property(r => r.Incoming).HasColumnName("incoming").IsConcurrencyToken();
            t.HasIndex(r => new { r.TenantId, r.CustomerId, r.Id }).HasDatabaseName("ix_document_customer");
            t.HasIndex(r => new { r.TenantId, r.PropertyId, r.Id }).HasDatabaseName("ix_document_property");
            t.HasIndex(r => new { r.TenantId, r.ProjectId, r.Id }).HasDatabaseName("ix_document_project");
            t.HasIndex(r => new { r.TenantId, r.EquipmentId, r.Id }).HasDatabaseName("ix_document_equipment");
        });
        builder.Entity<StoredVersion>(t =>
        {
            t.ToTable("file_version", checks =>
            {
                checks.HasCheckConstraint("ck_file_version_size", "size BETWEEN 8 AND 4194304");
                checks.HasCheckConstraint("ck_file_version_format", "format IN ('pdf','png','txt','odt')");
                checks.HasCheckConstraint("ck_file_version_parent", """
                    (version = 1 AND parent_id IS NULL AND reason IS NULL) OR
                    (version > 1 AND parent_id IS NOT NULL AND parent_id <> id AND reason IS NOT NULL AND length(btrim(reason)) > 0)
                    """);
                checks.HasCheckConstraint("ck_file_version_state", """
                    (state IN ('pending','unavailable') AND checked_at IS NULL)
                    OR (state IN ('ready','rejected') AND checked_at IS NOT NULL)
                    """);
                checks.HasCheckConstraint("ck_file_version_digest", "digest ~ '^[0-9a-f]{64}$'");
                checks.HasCheckConstraint("ck_file_version_number", "version >= 1");
            });
            t.HasKey(r => new { r.TenantId, r.Id }).HasName("pk_file_version");
            t.Property(r => r.TenantId).HasColumnName("tenant_id");
            t.Property(r => r.Id).HasColumnName("id");
            t.Property(r => r.DocumentId).HasColumnName("document_id");
            t.Property(r => r.Version).HasColumnName("version");
            t.Property(r => r.FileName).HasColumnName("file_name").HasMaxLength(140);
            t.Property(r => r.Format).HasColumnName("format").HasMaxLength(8);
            t.Property(r => r.Size).HasColumnName("size");
            t.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            t.Property(r => r.State).HasColumnName("state").HasMaxLength(16).IsConcurrencyToken();
            t.Property(r => r.CheckedAt).HasColumnName("checked_at");
            t.Property(r => r.ParentId).HasColumnName("parent_id");
            t.Property(r => r.Reason).HasColumnName("reason").HasMaxLength(200);
            t.HasAlternateKey(r => new { r.TenantId, r.DocumentId, r.Id }).HasName("ak_file_document_version");
            t.HasOne<StoredVersion>().WithMany().HasForeignKey(r => new { r.TenantId, r.DocumentId, r.ParentId })
                .HasPrincipalKey(r => new { r.TenantId, r.DocumentId, r.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_file_parent");
            t.HasIndex(r => new { r.TenantId, r.DocumentId }).IsUnique().HasFilter("state IN ('pending','unavailable')")
                .HasDatabaseName("ux_one_incoming_version");
            t.HasIndex(r => new { r.TenantId, r.ParentId }).IsUnique().HasFilter("state = 'ready' AND parent_id IS NOT NULL")
                .HasDatabaseName("ux_one_ready_successor");
            t.Property(r => r.ActorId).HasColumnName("actor_id");
            t.Property(r => r.CreatedAt).HasColumnName("created_at");
            t.HasIndex(r => new { r.TenantId, r.DocumentId, r.Version }).IsUnique().HasDatabaseName("ux_file_version");
            t.HasOne<DocumentRecord>().WithMany().HasForeignKey(r => new { r.TenantId, r.DocumentId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_file_document");
        });
        builder.Entity<RecognizedText>(t =>
        {
            t.ToTable("recognized_text", checks =>
            {
                checks.HasCheckConstraint("ck_recognition_digest", "digest ~ '^[0-9a-f]{64}$'");
                checks.HasCheckConstraint("ck_recognition_quality", "confidence BETWEEN 0 AND 100 AND pages BETWEEN 1 AND 10");
                checks.HasCheckConstraint("ck_recognition_content", "length(btrim(content)) > 0 AND octet_length(content) <= 131072");
                checks.HasCheckConstraint("ck_recognition_engine", "length(btrim(engine)) > 0");
            });
            t.HasKey(r => new { r.TenantId, r.VersionId }).HasName("pk_recognized_text");
            t.Property(r => r.TenantId).HasColumnName("tenant_id");
            t.Property(r => r.VersionId).HasColumnName("version_id");
            t.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            t.Property(r => r.Content).HasColumnName("content");
            t.Property(r => r.Confidence).HasColumnName("confidence");
            t.Property(r => r.Pages).HasColumnName("pages");
            t.Property(r => r.Engine).HasColumnName("engine").HasMaxLength(48);
            t.Property(r => r.CreatedAt).HasColumnName("created_at");
            t.Property(r => r.ActorId).HasColumnName("actor_id");
            t.HasOne<StoredVersion>().WithOne().HasForeignKey<RecognizedText>(r => new { r.TenantId, r.VersionId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_recognition_version");
        });
        builder.Entity<Quarantine>(t =>
        {
            t.ToTable("quarantine", checks =>
            {
                checks.HasCheckConstraint("ck_quarantine_limit", "content IS NULL OR octet_length(content) BETWEEN 8 AND 4194304");
            });
            t.HasKey(r => new { r.TenantId, r.VersionId }).HasName("pk_quarantine");
            t.Property(r => r.TenantId).HasColumnName("tenant_id");
            t.Property(r => r.VersionId).HasColumnName("version_id");
            t.Property(r => r.Content).HasColumnName("content");
            t.HasOne<StoredVersion>().WithOne().HasForeignKey<Quarantine>(r => new { r.TenantId, r.VersionId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quarantine_file");
        });
        builder.Entity<FileIndex>(t =>
        {
            t.ToTable("file_index");
            t.HasKey(r => new { r.TenantId, r.VersionId }).HasName("pk_file_index");
            t.Property(r => r.TenantId).HasColumnName("tenant_id");
            t.Property(r => r.VersionId).HasColumnName("version_id");
            t.Property(r => r.Subject).HasColumnName("subject").HasMaxLength(160);
            t.Property(r => r.ReleasedAt).HasColumnName("released_at");
            t.HasOne<StoredVersion>().WithOne().HasForeignKey<FileIndex>(r => new { r.TenantId, r.VersionId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_index_file");
            t.HasIndex(r => new { r.TenantId, r.Subject }).HasDatabaseName("ix_file_subject");
        });
        builder.Entity<ReviewNotice>(t =>
        {
            t.ToTable("review_notice", checks =>
            {
                checks.HasCheckConstraint("ck_review_notice_revision", "revision > 1");
            });
            t.HasKey(r => new { r.TenantId, r.Id }).HasName("pk_review_notice");
            t.Property(r => r.TenantId).HasColumnName("tenant_id");
            t.Property(r => r.Id).HasColumnName("id");
            t.Property(r => r.DocumentId).HasColumnName("document_id");
            t.Property(r => r.Revision).HasColumnName("revision");
            t.Property(r => r.ResponsibleId).HasColumnName("responsible_id");
            t.Property(r => r.DueOn).HasColumnName("due_on");
            t.HasOne<DocumentRecord>().WithMany().HasForeignKey(r => new { r.TenantId, r.DocumentId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_notice_document");
            t.HasIndex(r => new { r.TenantId, r.DocumentId, r.Revision }).IsUnique().HasDatabaseName("ux_review_once");
            t.HasIndex(r => new { r.TenantId, r.ResponsibleId, r.DueOn, r.Id }).HasDatabaseName("ix_review_due");
        });
    }
}
