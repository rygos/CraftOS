using Microsoft.EntityFrameworkCore;

namespace CraftOS.HumanResources;

internal sealed record QualificationKind(Guid TenantId, Guid Id, long Revision, string Name, bool Active,
    Guid ActorId, DateTime OccurredAt);

internal sealed record QualificationAssignment(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid Id,
    long Revision, Guid QualificationId, long KindRevision, DateOnly ValidFrom, DateOnly ValidThrough,
    bool Revoked, Guid ActorId, Guid ActorMembershipId, DateTime OccurredAt);

public sealed partial class HumanResourcesDbContext
{
    private static void ConfigureQualifications(ModelBuilder builder)
    {
        builder.Entity<QualificationKind>(row =>
        {
            row.ToTable("qualification_kind", t => t.HasCheckConstraint("ck_qualification_kind",
                "revision > 0 AND length(btrim(name)) > 0"));
            row.HasKey(r => new { r.TenantId, r.Id, r.Revision }).HasName("pk_qualification_kind");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Name).HasColumnName("name").HasMaxLength(90);
            row.Property(r => r.Active).HasColumnName("active");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<QualificationAssignment>(row =>
        {
            row.ToTable("qualification_assignment", t => t.HasCheckConstraint("ck_qualification_assignment",
                "revision > 0 AND valid_from <= valid_through AND valid_from >= DATE '2000-01-01' " +
                "AND valid_through <= DATE '2199-12-31' AND (revision > 1 OR NOT revoked)"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId, r.Id, r.Revision })
                .HasName("pk_qualification_assignment");
            row.HasOne<Employee>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId })
                .HasPrincipalKey(r => new { r.TenantId, r.CompanyId, r.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assignment_employee");
            row.HasOne<QualificationKind>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.QualificationId, r.KindRevision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_assignment_kind");
            row.HasIndex(r => new { r.TenantId, r.QualificationId, r.KindRevision }).HasDatabaseName("ix_assignment_kind");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.EmployeeId).HasColumnName("employee_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.QualificationId).HasColumnName("qualification_id");
            row.Property(r => r.KindRevision).HasColumnName("kind_revision");
            row.Property(r => r.ValidFrom).HasColumnName("valid_from");
            row.Property(r => r.ValidThrough).HasColumnName("valid_through");
            row.Property(r => r.Revoked).HasColumnName("revoked");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.ActorMembershipId).HasColumnName("actor_membership_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
    }
}
