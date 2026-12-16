using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

internal sealed record LoginKey(Guid UserId, string? PasswordHash, string? CodeDigest, DateTime? ActivateBefore, long Revision);
internal sealed record AccessGrant(Guid Id, Guid UserId, string Label, string Digest, DateTime IssuedAt,
    DateTime ExpiresAt, DateTime AbsoluteEnd, DateTime? RevokedAt, Guid? TenantId, Guid? MembershipId);
internal sealed record AccessEvent(Guid Id, Guid UserId, Guid ActorId, Guid? GrantId, string Action, DateTime OccurredAt);

internal static class AccessModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<LoginKey>(table =>
        {
            table.ToTable("login_key", t =>
            {
                t.HasCheckConstraint("ck_key_mode", """
                    (password_hash IS NOT NULL AND code_digest IS NULL AND activate_before IS NULL) OR
                    (password_hash IS NULL AND code_digest IS NOT NULL AND activate_before IS NOT NULL)
                    """);
                t.HasCheckConstraint("ck_key_revision", "revision > 0");
            });
            table.HasKey(k => k.UserId).HasName("pk_login_key");
            table.Property(k => k.UserId).HasColumnName("user_id").ValueGeneratedNever();
            table.Property(k => k.PasswordHash).HasColumnName("password_hash").HasMaxLength(512);
            table.Property(k => k.CodeDigest).HasColumnName("code_digest").HasMaxLength(64);
            table.HasIndex(k => k.CodeDigest).IsUnique().HasDatabaseName("uq_code_digest");
            table.Property(k => k.ActivateBefore).HasColumnName("activate_before");
            table.Property(k => k.Revision).HasColumnName("revision").IsConcurrencyToken();
            table.HasOne<UserAccount>().WithOne().HasForeignKey<LoginKey>(k => k.UserId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_login_key_account");
        });
        builder.Entity<AccessGrant>(table =>
        {
            table.ToTable("access_grant", t =>
            {
                t.HasCheckConstraint("ck_grant_kind", "(tenant_id IS NULL) = (membership_id IS NULL)");
                t.HasCheckConstraint("ck_grant_time", "issued_at < expires_at AND expires_at <= absolute_end");
                t.HasCheckConstraint("ck_grant_label", "length(btrim(label)) > 0");
            });
            table.HasKey(g => g.Id).HasName("pk_access_grant");
            table.Property(g => g.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(g => g.UserId).HasColumnName("user_id");
            table.Property(g => g.Label).HasColumnName("label").HasMaxLength(80);
            table.Property(g => g.Digest).HasColumnName("digest").HasMaxLength(64).IsConcurrencyToken();
            table.HasIndex(g => g.Digest).IsUnique().HasDatabaseName("uq_grant_digest");
            table.Property(g => g.IssuedAt).HasColumnName("issued_at");
            table.Property(g => g.ExpiresAt).HasColumnName("expires_at");
            table.Property(g => g.AbsoluteEnd).HasColumnName("absolute_end");
            table.Property(g => g.RevokedAt).HasColumnName("revoked_at").IsConcurrencyToken();
            table.Property(g => g.TenantId).HasColumnName("tenant_id");
            table.Property(g => g.MembershipId).HasColumnName("membership_id");
            table.HasIndex(g => new { g.UserId, g.TenantId, g.ExpiresAt }).HasDatabaseName("ix_grant_user");
            table.HasOne<UserAccount>().WithMany().HasForeignKey(g => g.UserId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_grant_account");
        });
        builder.Entity<AccessEvent>(table =>
        {
            table.ToTable("access_audit");
            table.HasKey(a => a.Id).HasName("pk_access_audit");
            table.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(a => a.UserId).HasColumnName("user_id");
            table.Property(a => a.ActorId).HasColumnName("actor_id");
            table.Property(a => a.GrantId).HasColumnName("grant_id");
            table.Property(a => a.Action).HasColumnName("action").HasMaxLength(40);
            table.Property(a => a.OccurredAt).HasColumnName("occurred_at");
        });
    }
}
