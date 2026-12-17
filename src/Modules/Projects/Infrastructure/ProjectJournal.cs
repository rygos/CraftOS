using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

internal sealed record ProjectRevision(Guid TenantId, Guid ProjectId, Guid CustomerId, Guid CompanyId,
    long Revision, Guid ActorId, DateTime OccurredAt, string Kind, string Content);

internal static class ProjectJournal
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<ProjectRevision>(row =>
        {
            row.ToTable("project_revision", t =>
            {
                t.HasCheckConstraint("ck_project_revision", "revision > 0 AND length(content) > 2");
                t.HasCheckConstraint("ck_project_operation", "kind IN ('leader','order','site','package','calculation'," +
                    "'value','approval','service','progress','close','phase','task','delay','deadline','deadline_review'," +
                    "'handover','defect','reassign','repair','verify_repair','warranty')");
            });
            row.HasKey(r => new { r.TenantId, r.ProjectId, r.Revision }).HasName("pk_project_revision");
            row.HasIndex(r => new { r.TenantId, r.ProjectId }).IsUnique().HasFilter("kind = 'close'")
                .HasDatabaseName("ux_project_close");
            row.HasOne<RegisteredProject>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.ProjectId, r.CustomerId, r.CompanyId })
                .HasPrincipalKey(r => new { r.TenantId, r.Id, r.CustomerId, r.CompanyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_revision_project");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.ProjectId).HasColumnName("project_id");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
            row.Property(r => r.Kind).HasColumnName("kind").HasMaxLength(18);
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(8388608);
        });
    }
}

internal sealed record AssignedSite(Guid Id, string Number, string Name, long PropertyRevision, ProjectMember[] Readers)
{
    internal bool Visible(CustomerScope scope) => scope.Rights.Properties.Read &&
        (scope.Creator || Readers.Length == 0 || Readers.Any(p => p.MembershipId == scope.MembershipId &&
            p.Person.UserId == scope.ActorId));
}

internal sealed record WorkEvent(ProjectPerson? Leader = null, ProjectOrder? Order = null,
    AssignedSite? Site = null, ProjectPackage? Package = null, ProjectValue[]? Values = null,
    ProjectService? Service = null, ProjectClosure? Closure = null,
    WorkPhase? Phase = null, WorkTask? Task = null, WorkDelay? Delay = null, WorkDeadline? Deadline = null);

internal sealed class WorkState
{
    internal long Revision { get; private set; }
    internal InspectionHistory Inspections { get; } = new();
    internal ProjectPerson? Leader { get; private set; }
    internal ProjectClosure? Closure { get; private set; }
    internal Dictionary<Guid, ProjectOrder> Orders { get; } = [];
    internal Dictionary<Guid, AssignedSite> Sites { get; } = [];
    internal Dictionary<Guid, ProjectPackage> Packages { get; } = [];
    internal Dictionary<Guid, ProjectValue> Values { get; } = [];
    internal Dictionary<Guid, WorkPhase> Phases { get; } = [];
    internal Dictionary<Guid, WorkTask> Tasks { get; } = [];
    internal List<WorkDelay> Delays { get; } = [];
    internal Dictionary<Guid, WorkDeadline> Deadlines { get; } = [];
    internal Dictionary<Guid, ProjectService> Services { get; } = [];

    internal void Apply(ProjectRevision row)
    {
        if (row.Revision != Revision + 1) throw new CustomerException(CustomerError.Unavailable);
        if (InspectionHistory.IsInspection(row.Kind))
        {
            Inspections.Apply(row);
            Revision = row.Revision;
            return;
        }
        if (Closure != null) throw new CustomerException(CustomerError.Unavailable);
        var change = JsonSerializer.Deserialize<WorkEvent>(row.Content) ?? throw new CustomerException(CustomerError.Unavailable);
        if (change.Leader != null) Leader = change.Leader;
        if (change.Order != null) Orders[change.Order.Id] = change.Order;
        if (change.Site != null) Sites[change.Site.Id] = change.Site;
        if (change.Package != null) Packages[change.Package.Id] = change.Package;
        if (change.Values != null)
            foreach (var item in change.Values) Values[item.Id] = item;
        if (change.Service != null) Services[change.Service.Id] = change.Service;
        if (change.Phase != null) Phases[change.Phase.Id] = change.Phase;
        if (change.Task != null) Tasks[change.Task.Id] = change.Task;
        if (change.Delay != null) Delays.Add(change.Delay);
        if (change.Deadline != null) Deadlines[change.Deadline.Id] = change.Deadline;
        Closure = change.Closure;
        Revision = row.Revision;
    }
}
