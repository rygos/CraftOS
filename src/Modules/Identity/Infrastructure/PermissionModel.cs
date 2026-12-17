using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

internal sealed record PermissionVersion(Guid TenantId, long Revision);
internal sealed record PermissionRole(Guid TenantId, Guid Id, string Name, string NameKey, string[] Permissions);
internal sealed record MemberPolicy(Guid TenantId, Guid MembershipId, Guid UserId, Guid[] RoleIds, string[] Allow, string[] Deny);
internal sealed record PermissionAudit(Guid TenantId, long Revision, Guid ActorId, Guid TargetId,
    string Action, string Changes, DateTime OccurredAt);
internal sealed record NetworkPolicy(int Id, long Revision, string[] Allow, string[] Deny);
internal sealed record NetworkAudit(long Revision, Guid ActorId, string[] Allow, string[] Deny, DateTime OccurredAt);

internal static class PermissionModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<PermissionVersion>(table =>
        {
            table.ToTable("permission_version", t => t.HasCheckConstraint("ck_permission_version", "revision > 0"));
            table.HasKey(v => v.TenantId).HasName("pk_permission_version");
            table.Property(v => v.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
            table.Property(v => v.Revision).HasColumnName("revision").IsConcurrencyToken();
        });
        builder.Entity<PermissionRole>(table =>
        {
            table.ToTable("permission_role", t => t.HasCheckConstraint("ck_permission_name", "length(btrim(name)) > 0"));
            table.HasKey(r => new { r.TenantId, r.Id }).HasName("pk_permission_role");
            table.Property(r => r.TenantId).HasColumnName("tenant_id");
            table.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(r => r.Name).HasColumnName("name").HasMaxLength(80);
            table.Property(r => r.NameKey).HasColumnName("name_key").HasMaxLength(160);
            table.Property(r => r.Permissions).HasColumnName("permissions").HasColumnType("text[]");
            table.HasIndex(r => new { r.TenantId, r.NameKey }).IsUnique().HasDatabaseName("uq_permission_name");
        });
        builder.Entity<MemberPolicy>(table =>
        {
            table.ToTable("member_policy", t =>
            {
                t.HasCheckConstraint("ck_policy_disjoint", "NOT (allowed && denied)");
                t.HasCheckConstraint("ck_policy_roles", "cardinality(role_ids) <= 64");
            });
            table.HasKey(m => new { m.TenantId, m.MembershipId }).HasName("pk_member_policy");
            table.Property(m => m.TenantId).HasColumnName("tenant_id");
            table.Property(m => m.MembershipId).HasColumnName("membership_id");
            table.Property(m => m.UserId).HasColumnName("user_id");
            table.Property(m => m.RoleIds).HasColumnName("role_ids").HasColumnType("uuid[]");
            table.Property(m => m.Allow).HasColumnName("allowed").HasColumnType("text[]");
            table.Property(m => m.Deny).HasColumnName("denied").HasColumnType("text[]");
            table.HasOne<UserAccount>().WithMany().HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_policy_user");
            table.HasIndex(m => m.UserId).HasDatabaseName("ix_policy_user");
        });
        builder.Entity<PermissionAudit>(table =>
        {
            table.ToTable("permission_audit", t => t.HasCheckConstraint("ck_permission_audit_version", "revision > 0"));
            table.HasKey(a => new { a.TenantId, a.Revision }).HasName("pk_permission_audit");
            table.Property(a => a.TenantId).HasColumnName("tenant_id");
            table.Property(a => a.Revision).HasColumnName("revision");
            table.Property(a => a.ActorId).HasColumnName("actor_id");
            table.Property(a => a.TargetId).HasColumnName("target_id");
            table.Property(a => a.Action).HasColumnName("action").HasMaxLength(48);
            table.Property(a => a.Changes).HasColumnName("changes").HasColumnType("jsonb");
            table.Property(a => a.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<NetworkPolicy>(table =>
        {
            table.ToTable("network_policy", t => t.HasCheckConstraint("ck_network_singleton", "id = 1 AND revision >= 0"));
            table.HasKey(p => p.Id).HasName("pk_network_policy");
            table.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(p => p.Revision).HasColumnName("revision").IsConcurrencyToken();
            table.Property(p => p.Allow).HasColumnName("allowed").HasColumnType("text[]");
            table.Property(p => p.Deny).HasColumnName("denied").HasColumnType("text[]");
        });
        builder.Entity<NetworkAudit>(table =>
        {
            table.ToTable("network_audit", t => t.HasCheckConstraint("ck_network_audit_version", "revision > 0"));
            table.HasKey(a => a.Revision).HasName("pk_network_audit");
            table.Property(a => a.Revision).HasColumnName("revision").ValueGeneratedNever();
            table.Property(a => a.ActorId).HasColumnName("actor_id");
            table.Property(a => a.Allow).HasColumnName("allowed").HasColumnType("text[]");
            table.Property(a => a.Deny).HasColumnName("denied").HasColumnType("text[]");
            table.Property(a => a.OccurredAt).HasColumnName("occurred_at");
        });
    }
}
