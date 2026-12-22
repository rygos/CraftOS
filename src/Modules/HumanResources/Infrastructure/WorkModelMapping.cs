using Microsoft.EntityFrameworkCore;

namespace CraftOS.HumanResources;

public sealed partial class HumanResourcesDbContext
{
    private static void ConfigureWorkModels(ModelBuilder builder)
    {
        builder.Entity<WorkModel>(row =>
        {
            row.ToTable("work_model", t => t.HasCheckConstraint("ck_work_model", """
                revision > 0 AND length(trim(name)) > 0
                AND monday BETWEEN 0 AND 1440 AND tuesday BETWEEN 0 AND 1440
                AND wednesday BETWEEN 0 AND 1440 AND thursday BETWEEN 0 AND 1440
                AND friday BETWEEN 0 AND 1440 AND saturday BETWEEN 0 AND 1440 AND sunday BETWEEN 0 AND 1440
                AND (credit_work OR credit_travel OR credit_break)
                AND maximum_shift_minutes > 0 AND minimum_rest_minutes > 0
                """));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id, r.Revision }).HasName("pk_work_model");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Name).HasColumnName("name").HasMaxLength(90);
            row.Property(r => r.Monday).HasColumnName("monday");
            row.Property(r => r.Tuesday).HasColumnName("tuesday");
            row.Property(r => r.Wednesday).HasColumnName("wednesday");
            row.Property(r => r.Thursday).HasColumnName("thursday");
            row.Property(r => r.Friday).HasColumnName("friday");
            row.Property(r => r.Saturday).HasColumnName("saturday");
            row.Property(r => r.Sunday).HasColumnName("sunday");
            row.Property(r => r.CreditWork).HasColumnName("credit_work");
            row.Property(r => r.CreditTravel).HasColumnName("credit_travel");
            row.Property(r => r.CreditBreak).HasColumnName("credit_break");
            row.Property(r => r.MaximumShiftMinutes).HasColumnName("maximum_shift_minutes");
            row.Property(r => r.MinimumRestMinutes).HasColumnName("minimum_rest_minutes");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.ActorMembershipId).HasColumnName("actor_membership_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });

        builder.Entity<WorkAssignment>(row =>
        {
            row.ToTable("work_assignment", t => t.HasCheckConstraint("ck_work_assignment", """
                revision > 0 AND (revision > 1 OR NOT revoked)
                AND from_day >= DATE '2000-01-01' AND from_day < DATE '2200-01-01'
                AND (until_exclusive IS NULL OR (from_day < until_exclusive AND until_exclusive <= DATE '2200-01-01'))
                """));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId, r.Id, r.Revision })
                .HasName("pk_work_assignment");
            row.HasOne<Employee>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId })
                .HasPrincipalKey(r => new { r.TenantId, r.CompanyId, r.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_work_assignment_employee");
            row.HasOne<WorkModel>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.CompanyId, r.ModelId, r.ModelRevision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_work_assignment_model");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.EmployeeId).HasColumnName("employee_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.ModelId).HasColumnName("model_id");
            row.Property(r => r.ModelRevision).HasColumnName("model_revision");
            row.Property(r => r.From).HasColumnName("from_day");
            row.Property(r => r.UntilExclusive).HasColumnName("until_exclusive");
            row.Property(r => r.Revoked).HasColumnName("revoked");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.ActorMembershipId).HasColumnName("actor_membership_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
    }
}
