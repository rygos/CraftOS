using System.Text;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Documents;

internal sealed record SearchSegment(Guid TenantId, Guid VersionId, int Position, string Digest, string Content)
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<SearchSegment>(t =>
        {
            t.ToTable("search_segment", checks =>
            {
                checks.HasCheckConstraint("ck_search_segment_position", "position BETWEEN 0 AND 255");
                checks.HasCheckConstraint("ck_search_segment_size", "octet_length(content) BETWEEN 1 AND 131072");
                checks.HasCheckConstraint("ck_search_segment_digest", "length(digest) = 64");
            });
            t.HasKey(r => new { r.TenantId, r.VersionId, r.Position }).HasName("pk_search_segment");
            t.Property(r => r.TenantId).HasColumnName("tenant_id");
            t.Property(r => r.VersionId).HasColumnName("version_id");
            t.Property(r => r.Position).HasColumnName("position");
            t.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            t.Property(r => r.Content).HasColumnName("content");
            t.HasOne<StoredVersion>().WithMany().HasForeignKey(r => new { r.TenantId, r.VersionId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_search_segment_version");
        });
    }

    // Keep individual vectors bounded. Prefer a word boundary and keep UTF-16 pairs together.
    internal static IEnumerable<SearchSegment> Split(Guid tenantId, Guid version, string digest, byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes);
        var ordinal = 0;
        for (var start = 0; start < text.Length;)
        {
            var end = Math.Min(start + 32768, text.Length);
            if (end < text.Length)
            {
                var boundary = end;
                while (boundary > start + 16384 && !char.IsWhiteSpace(text[boundary - 1])) boundary--;
                if (boundary > start + 16384) end = boundary;
                else if (char.IsHighSurrogate(text[end - 1])) end--;
            }
            yield return new(tenantId, version, ordinal++, digest, text[start..end]);
            start = end;
        }
    }
}
