using Microsoft.EntityFrameworkCore;

namespace CraftOS.HumanResources;

// Planning can project effective windows without reading the category or the HR audit trail.
internal sealed record AbsencePeriod(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid Id,
    long Revision, DateTimeOffset StartUtc, DateTimeOffset EndUtc, bool Revoked);

internal sealed record AbsenceDetail(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid Id,
    long Revision, string Kind, bool AllDay, Guid ActorId, Guid ActorMembershipId, DateTime OccurredAt);

public sealed partial class HumanResourcesDbContext
{
    private static void ConfigureAbsences(ModelBuilder builder)
    {
        builder.Entity<AbsencePeriod>(row =>
        {
            row.ToTable("absence_period", t => t.HasCheckConstraint("ck_absence_period",
                "revision > 0 AND start_utc < end_utc AND (revision > 1 OR NOT revoked)"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId, r.Id, r.Revision })
                .HasName("pk_absence_period");
            row.HasOne<Employee>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId })
                .HasPrincipalKey(r => new { r.TenantId, r.CompanyId, r.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_absence_employee");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.EmployeeId).HasColumnName("employee_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.StartUtc).HasColumnName("start_utc");
            row.Property(r => r.EndUtc).HasColumnName("end_utc");
            row.Property(r => r.Revoked).HasColumnName("revoked");
        });
        builder.Entity<AbsenceDetail>(row =>
        {
            row.ToTable("absence_detail", t => t.HasCheckConstraint("ck_absence_kind",
                "kind IN ('vacation', 'illness', 'school')"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId, r.Id, r.Revision })
                .HasName("pk_absence_detail");
            row.HasOne<AbsencePeriod>().WithOne().HasForeignKey<AbsenceDetail>(r =>
                new { r.TenantId, r.CompanyId, r.EmployeeId, r.Id, r.Revision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_absence_period");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.EmployeeId).HasColumnName("employee_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Kind).HasColumnName("kind").HasMaxLength(8);
            row.Property(r => r.AllDay).HasColumnName("all_day");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.ActorMembershipId).HasColumnName("actor_membership_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
    }
}
