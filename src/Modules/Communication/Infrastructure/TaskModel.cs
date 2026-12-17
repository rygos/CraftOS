using Microsoft.EntityFrameworkCore;

namespace CraftOS.Communication;

internal sealed record AssignedTask(Guid TenantId, Guid Id, Guid CustomerId, Guid MessageId, Guid? CompanyId,
    Guid ActorId, Guid ActorMembership, Guid ResponsibleId, Guid ResponsibleMembership, string ResponsibleName,
    Guid RequestId, string Title, DateOnly Due, DateTime CreatedAt);
internal sealed record FinishedTask(Guid TenantId, Guid TaskId, Guid ActorId, Guid MembershipId, DateTime CompletedAt);

internal static class TaskModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<AssignedTask>(row =>
        {
            row.ToTable("internal_task", table => table.HasCheckConstraint("ck_task_title", "length(btrim(title)) > 0"));
            row.HasKey(r => new { r.TenantId, r.Id }).HasName("pk_internal_task");
            row.HasIndex(r => new { r.TenantId, r.ActorId, r.RequestId }).IsUnique().HasDatabaseName("ux_task_request");
            row.HasIndex(r => new { r.TenantId, r.CustomerId, r.Id }).HasDatabaseName("ix_tasks_customer");
            row.HasOne<StoredMessage>().WithMany().HasForeignKey(r => new { r.TenantId, r.MessageId, r.CustomerId })
                .HasPrincipalKey(m => new { m.TenantId, m.Id, m.CustomerId }).HasConstraintName("fk_task_message")
                .OnDelete(DeleteBehavior.Restrict);
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.MessageId).HasColumnName("message_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.ActorMembership).HasColumnName("actor_membership");
            row.Property(r => r.ResponsibleId).HasColumnName("responsible_id");
            row.Property(r => r.ResponsibleMembership).HasColumnName("responsible_membership");
            row.Property(r => r.ResponsibleName).HasColumnName("responsible_name").HasMaxLength(160);
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.Title).HasColumnName("title").HasMaxLength(160);
            row.Property(r => r.Due).HasColumnName("due");
            row.Property(r => r.CreatedAt).HasColumnName("created_at");
        });
        builder.Entity<FinishedTask>(row =>
        {
            row.ToTable("task_completion");
            row.HasKey(r => new { r.TenantId, r.TaskId }).HasName("pk_task_completion");
            row.HasOne<AssignedTask>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.TaskId, r.ActorId, r.MembershipId })
                .HasPrincipalKey(t => new { t.TenantId, t.Id, t.ResponsibleId, t.ResponsibleMembership })
                .HasConstraintName("fk_completion_assignee").OnDelete(DeleteBehavior.Restrict);
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.TaskId).HasColumnName("task_id");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.MembershipId).HasColumnName("membership_id");
            row.Property(r => r.CompletedAt).HasColumnName("completed_at");
        });
    }
}
