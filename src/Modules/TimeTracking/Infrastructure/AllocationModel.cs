using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

internal sealed record Allocation(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid Id,
    Guid TimesheetId, Guid RequestId, long StartUtcTicks, long EndUtcTicks, bool Billable,
    Guid CustomerId, Guid ProjectId, long ProjectRevision, Guid OrderId, Guid SiteId, Guid PackageId,
    Guid TaskId, Guid ActorId, Guid MembershipId, DateTime RecordedAt);

public sealed partial class TimeTrackingDbContext
{
    private static void ConfigureAllocations(ModelBuilder builder)
    {
        builder.Entity<Allocation>(row =>
        {
            row.ToTable("allocation", t =>
            {
                t.HasCheckConstraint("ck_allocation_bounds", Bounds);
                t.HasCheckConstraint("ck_allocation_revision", "project_revision > 0");
                t.HasCheckConstraint("ck_allocation_ids",
                    "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (id, request_id, customer_id, " +
                    "project_id, order_id, site_id, package_id, task_id, actor_id, membership_id)");
            });
            row.HasKey(a => new { a.TenantId, a.CompanyId, a.EmployeeId, a.Id }).HasName("pk_allocation");
            row.HasOne<Timesheet>().WithMany().HasForeignKey(a =>
                new { a.TenantId, a.CompanyId, a.EmployeeId, a.TimesheetId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_allocation_timesheet");
            row.HasIndex(a => new { a.TenantId, a.CompanyId, a.EmployeeId, a.RequestId })
                .IsUnique().HasDatabaseName("ux_allocation_request");
            row.HasIndex(a => new { a.TenantId, a.CompanyId, a.EmployeeId, a.TimesheetId, a.StartUtcTicks })
                .HasDatabaseName("ix_allocation_start");
            row.Property(a => a.TenantId).HasColumnName("tenant_id");
            row.Property(a => a.CompanyId).HasColumnName("company_id");
            row.Property(a => a.EmployeeId).HasColumnName("employee_id");
            row.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
            row.Property(a => a.TimesheetId).HasColumnName("timesheet_id");
            row.Property(a => a.RequestId).HasColumnName("request_id");
            row.Property(a => a.StartUtcTicks).HasColumnName("start_utc_ticks");
            row.Property(a => a.EndUtcTicks).HasColumnName("end_utc_ticks");
            row.Property(a => a.Billable).HasColumnName("billable");
            row.Property(a => a.CustomerId).HasColumnName("customer_id");
            row.Property(a => a.ProjectId).HasColumnName("project_id");
            row.Property(a => a.ProjectRevision).HasColumnName("project_revision");
            row.Property(a => a.OrderId).HasColumnName("order_id");
            row.Property(a => a.SiteId).HasColumnName("site_id");
            row.Property(a => a.PackageId).HasColumnName("package_id");
            row.Property(a => a.TaskId).HasColumnName("task_id");
            row.Property(a => a.ActorId).HasColumnName("actor_id");
            row.Property(a => a.MembershipId).HasColumnName("membership_id");
            row.Property(a => a.RecordedAt).HasColumnName("recorded_at");
        });
    }
}
