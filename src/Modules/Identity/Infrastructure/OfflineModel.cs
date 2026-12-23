using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

// No bearer, private key or device serial number. Revocation appends a terminal
// revision with no expiry. Online session expiry alone never extends a grant.
internal sealed record OfflineRevision(Guid UserId, Guid TenantId, Guid MembershipId, Guid CompanyId,
    Guid DeviceId, long Revision, Guid RequestId, Guid SessionId, string KeyDigest, string WorkplaceStamp, DateTime RecordedAt,
    DateTime? ExpiresAt);

internal static class OfflineModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<OfflineRevision>(table =>
        {
            table.ToTable("offline_revision", t =>
            {
                t.HasCheckConstraint("ck_offline_version", "revision > 0 AND (revision > 1 OR expires_at IS NOT NULL)");
                t.HasCheckConstraint("ck_offline_time", "expires_at IS NULL OR (expires_at > recorded_at AND expires_at <= recorded_at + interval '720 hours')");
                t.HasCheckConstraint("ck_offline_key", "key_digest ~ '^[0-9A-F]{64}$'");
                t.HasCheckConstraint("ck_offline_workplace", "workplace_stamp ~ '^[0-9A-F]{64}$'");
            });
            table.HasKey(r => new { r.UserId, r.TenantId, r.MembershipId, r.CompanyId, r.DeviceId, r.Revision })
                .HasName("pk_offline_revision");
            table.Property(r => r.UserId).HasColumnName("user_id");
            table.Property(r => r.TenantId).HasColumnName("tenant_id");
            table.Property(r => r.MembershipId).HasColumnName("membership_id");
            table.Property(r => r.CompanyId).HasColumnName("company_id");
            table.Property(r => r.DeviceId).HasColumnName("device_id");
            table.Property(r => r.Revision).HasColumnName("revision");
            table.Property(r => r.RequestId).HasColumnName("request_id");
            table.Property(r => r.SessionId).HasColumnName("session_id");
            table.Property(r => r.KeyDigest).HasColumnName("key_digest").HasMaxLength(64);
            table.Property(r => r.WorkplaceStamp).HasColumnName("workplace_stamp").HasMaxLength(64);
            table.Property(r => r.RecordedAt).HasColumnName("recorded_at");
            table.Property(r => r.ExpiresAt).HasColumnName("expires_at");
            table.HasIndex(r => new { r.UserId, r.TenantId, r.MembershipId, r.CompanyId, r.RequestId })
                .IsUnique().HasDatabaseName("uq_offline_request");
            table.HasIndex(r => new { r.UserId, r.TenantId, r.MembershipId, r.CompanyId, r.KeyDigest })
                .HasFilter("revision = 1").IsUnique().HasDatabaseName("uq_offline_key");
            table.HasOne<UserAccount>().WithMany().HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_offline_user");
            table.HasOne<AccessGrant>().WithMany().HasForeignKey(r => r.SessionId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_offline_session");
        });
    }
}
