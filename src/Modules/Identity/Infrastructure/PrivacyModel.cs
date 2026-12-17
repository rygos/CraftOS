using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

internal sealed record PrivacyHold(Guid GrantId, string Reason, DateOnly ReviewOn);
internal sealed record PrivacyReceipt(Guid CaseId, string Action, Guid UserId, Guid TenantId, Guid MembershipId,
    string Scope, int Removed, int Blocked, DateTime OccurredAt);

internal static class PrivacyModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<PrivacyHold>(table =>
        {
            table.ToTable("privacy_hold", t => t.HasCheckConstraint("ck_privacy_reason",
                "reason IN ('legal-obligation', 'legal-claim')"));
            table.HasKey(x => x.GrantId).HasName("pk_privacy_hold");
            table.Property(x => x.GrantId).HasColumnName("grant_id").ValueGeneratedNever();
            table.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(32);
            table.Property(x => x.ReviewOn).HasColumnName("review_on");
            table.HasOne<AccessGrant>().WithOne().HasForeignKey<PrivacyHold>(x => x.GrantId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_hold_grant");
        });
        builder.Entity<PrivacyReceipt>(table =>
        {
            table.ToTable("privacy_receipt", t =>
            {
                t.HasCheckConstraint("ck_privacy_action", "action IN ('disclose','erase')");
                t.HasCheckConstraint("ck_privacy_scope", "scope IN ('tenant','tenant-and-profile')");
                t.HasCheckConstraint("ck_privacy_counts", "removed >= 0 AND blocked >= 0");
            });
            table.HasKey(x => new { x.CaseId, x.Action }).HasName("pk_privacy_receipt");
            table.Property(x => x.CaseId).HasColumnName("case_id");
            table.Property(x => x.Action).HasColumnName("action").HasMaxLength(12);
            table.Property(x => x.UserId).HasColumnName("user_id");
            table.Property(x => x.TenantId).HasColumnName("tenant_id");
            table.Property(x => x.MembershipId).HasColumnName("membership_id");
            table.Property(x => x.Scope).HasColumnName("scope").HasMaxLength(24);
            table.Property(x => x.Removed).HasColumnName("removed");
            table.Property(x => x.Blocked).HasColumnName("blocked");
            table.Property(x => x.OccurredAt).HasColumnName("occurred_at");
            table.HasIndex(x => new { x.UserId, x.TenantId, x.OccurredAt }).HasDatabaseName("ix_privacy_subject");
            table.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_privacy_user");
        });
    }
}
