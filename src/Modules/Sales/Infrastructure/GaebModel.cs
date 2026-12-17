using Microsoft.EntityFrameworkCore;

namespace CraftOS.Sales.Infrastructure;

internal sealed record GaebRevision(Guid TenantId, Guid CompanyId, Guid Id, long Revision, long? ParentRevision,
    string Title, int Phase, string Version, int Positions, Guid RequestId, string RequestDigest, string SourceDigest,
    string Content, string? Reason, Guid ActorId, DateTime OccurredAt);

internal static class GaebModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<GaebRevision>(row =>
        {
            row.ToTable("gaeb_draft", table =>
            {
                table.HasCheckConstraint("ck_gaeb_parent", """
                    (revision = 1 AND parent_revision IS NULL AND reason IS NULL)
                    OR (revision > 1 AND parent_revision IS NOT NULL AND parent_revision = revision - 1
                        AND reason IS NOT NULL AND length(btrim(reason)) > 0)
                    """);
                table.HasCheckConstraint("ck_gaeb_profile", """
                    phase IN (81,83) AND version IN ('3.3','3.4') AND positions BETWEEN 1 AND 500
                        AND length(btrim(title)) > 0 AND length(content) BETWEEN 2 AND 6291456
                    """);
                table.HasCheckConstraint("ck_gaeb_digest", """
                    source_digest ~ '^[0-9A-F]{64}$' AND request_digest ~ '^[0-9A-F]{64}$'
                    """);
            });
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id, r.Revision }).HasName("pk_gaeb_draft");
            row.HasOne<GaebRevision>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.CompanyId, r.Id, r.ParentRevision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_gaeb_previous");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.ActorId, r.RequestId }).IsUnique()
                .HasDatabaseName("ux_gaeb_request");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Id, r.ParentRevision }).HasDatabaseName("ix_gaeb_parent");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.ParentRevision).HasColumnName("parent_revision");
            row.Property(r => r.Title).HasColumnName("title").HasMaxLength(60);
            row.Property(r => r.Phase).HasColumnName("phase");
            row.Property(r => r.Version).HasColumnName("version").HasMaxLength(3);
            row.Property(r => r.Positions).HasColumnName("positions");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.RequestDigest).HasColumnName("request_digest").HasMaxLength(64);
            row.Property(r => r.SourceDigest).HasColumnName("source_digest").HasMaxLength(64);
            row.Property(r => r.Content).HasColumnName("content");
            row.Property(r => r.Reason).HasColumnName("reason").HasMaxLength(240);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
    }
}
