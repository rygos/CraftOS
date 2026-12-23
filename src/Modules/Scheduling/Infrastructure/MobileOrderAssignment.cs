using Microsoft.EntityFrameworkCore;

namespace CraftOS.Scheduling;

// A stream has one branch, booking and employee. A withdrawal copies the original evidence.
internal sealed record MobileOrderAssignment(Guid TenantId, Guid CompanyId, Guid BranchId, Guid AppointmentId,
    Guid EmployeeId, long Revision, long? PreviousRevision, Guid Id, Guid RequestId, bool Withdrawn,
    long AllocationRevision, Guid? TeamId, long EmployeeRevision, Guid UserId, Guid MembershipId,
    Guid CustomerId, Guid ProjectId, long ProjectRevision, Guid TaskId, Guid PackageId, Guid OrderId, Guid SiteId,
    Guid ActorId, Guid ActorMembershipId, DateTime OccurredAt);

public sealed partial class SchedulingDbContext
{
    private static void ConfigureMobileOrders(ModelBuilder builder)
    {
        builder.Entity<MobileOrderAssignment>(row =>
        {
            row.ToTable("mobile_order_assignment", table =>
            {
                table.HasCheckConstraint("ck_mobile_order_revisions",
                    "allocation_revision > 0 AND employee_revision > 0 AND project_revision > 0 AND " +
                    "((revision = 1 AND previous_revision IS NULL AND NOT withdrawn) OR " +
                    "(revision > 1 AND previous_revision IS NOT NULL AND previous_revision = revision - 1))");
                table.HasCheckConstraint("ck_mobile_order_ids",
                    "'00000000-0000-0000-0000-000000000000'::uuid NOT IN " +
                    "(tenant_id, company_id, branch_id, appointment_id, employee_id, id, request_id, COALESCE(team_id, branch_id), " +
                    "user_id, membership_id, customer_id, project_id, task_id, package_id, order_id, site_id, " +
                    "actor_id, actor_membership_id)");
            });
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.BranchId, r.AppointmentId, r.EmployeeId, r.Revision })
                .HasName("pk_mobile_order_assignment");
            row.HasOne<MobileOrderAssignment>().WithMany().HasForeignKey(r => new
                { r.TenantId, r.CompanyId, r.BranchId, r.AppointmentId, r.EmployeeId, r.PreviousRevision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_mobile_order_previous");
            row.HasOne<Allocation>().WithMany().HasForeignKey(r => new
                { r.TenantId, r.CompanyId, r.AppointmentId, r.AllocationRevision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_mobile_order_allocation");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Id }).IsUnique()
                .HasDatabaseName("ux_mobile_order_id");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.RequestId }).IsUnique()
                .HasDatabaseName("ux_mobile_order_request");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.BranchId, r.EmployeeId, r.ProjectId })
                .HasDatabaseName("ix_mobile_order_person");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.BranchId).HasColumnName("branch_id");
            row.Property(r => r.AppointmentId).HasColumnName("appointment_id");
            row.Property(r => r.EmployeeId).HasColumnName("employee_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.PreviousRevision).HasColumnName("previous_revision");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.Withdrawn).HasColumnName("withdrawn");
            row.Property(r => r.AllocationRevision).HasColumnName("allocation_revision");
            row.Property(r => r.TeamId).HasColumnName("team_id");
            row.Property(r => r.EmployeeRevision).HasColumnName("employee_revision");
            row.Property(r => r.UserId).HasColumnName("user_id");
            row.Property(r => r.MembershipId).HasColumnName("membership_id");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.ProjectId).HasColumnName("project_id");
            row.Property(r => r.ProjectRevision).HasColumnName("project_revision");
            row.Property(r => r.TaskId).HasColumnName("task_id");
            row.Property(r => r.PackageId).HasColumnName("package_id");
            row.Property(r => r.OrderId).HasColumnName("order_id");
            row.Property(r => r.SiteId).HasColumnName("site_id");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.ActorMembershipId).HasColumnName("actor_membership_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
    }
}
