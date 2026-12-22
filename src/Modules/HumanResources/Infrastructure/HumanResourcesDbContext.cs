using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.HumanResources;

internal sealed record Employee(Guid TenantId, Guid Id, Guid CompanyId, string Number, Guid ActorId, DateTime OccurredAt);
internal sealed record EmployeeRevision(Guid TenantId, Guid EmployeeId, Guid CompanyId, long Revision,
    string Name, string Job, Guid? BranchId, Guid? TeamId, Guid? MembershipId, bool Active, Guid ActorId, DateTime OccurredAt);

internal sealed record EmployeeQualification(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid QualificationId,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntilExclusive);

public sealed partial class HumanResourcesDbContext(DbContextOptions<HumanResourcesDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "personnel"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "personnel"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("personnel");
        ConfigureQualifications(builder);
        ConfigureAbsences(builder);
        ConfigureWorkModels(builder);
        builder.Entity<Employee>(row =>
        {
            row.ToTable("employee", t => t.HasCheckConstraint("ck_employee_number", "number ~ '^[A-Z0-9][A-Z0-9._/-]*$'"));
            row.HasKey(r => new { r.TenantId, r.Id }).HasName("pk_employee");
            row.HasAlternateKey(r => new { r.TenantId, r.CompanyId, r.Id }).HasName("uq_employee_home");
            row.HasIndex(r => new { r.TenantId, r.Number }).IsUnique().HasDatabaseName("ux_employee_number");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Number).HasColumnName("number").HasMaxLength(32);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<EmployeeQualification>(row =>
        {
            row.ToTable("employee_qualification", t => t.HasCheckConstraint("ck_employee_qualification_window",
                "qualification_id <> '00000000-0000-0000-0000-000000000000' AND valid_from < valid_until_exclusive"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId, r.QualificationId, r.ValidFrom, r.ValidUntilExclusive })
                .HasName("pk_employee_qualification");
            row.HasOne<Employee>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId })
                .HasPrincipalKey(r => new { r.TenantId, r.CompanyId, r.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_employee_qualification_home");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.EmployeeId).HasColumnName("employee_id");
            row.Property(r => r.QualificationId).HasColumnName("qualification_id");
            row.Property(r => r.ValidFrom).HasColumnName("valid_from");
            row.Property(r => r.ValidUntilExclusive).HasColumnName("valid_until_exclusive");
        });
        builder.Entity<EmployeeRevision>(row =>
        {
            row.ToTable("employee_revision", t => t.HasCheckConstraint("ck_employee_revision",
                "revision > 0 AND length(trim(name)) > 0 AND length(trim(job)) > 0"));
            row.HasKey(r => new { r.TenantId, r.EmployeeId, r.Revision }).HasName("pk_employee_revision");
            row.HasOne<Employee>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.EmployeeId })
                .HasPrincipalKey(r => new { r.TenantId, r.CompanyId, r.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_employee_revision_home");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.MembershipId }).HasDatabaseName("ix_employee_member");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.EmployeeId).HasColumnName("employee_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Name).HasColumnName("name").HasMaxLength(120);
            row.Property(r => r.Job).HasColumnName("job").HasMaxLength(90);
            row.Property(r => r.BranchId).HasColumnName("branch_id");
            row.Property(r => r.TeamId).HasColumnName("team_id");
            row.Property(r => r.MembershipId).HasColumnName("membership_id");
            row.Property(r => r.Active).HasColumnName("active");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
    }
}

public sealed class HumanResourcesDesignTimeFactory : IDesignTimeDbContextFactory<HumanResourcesDbContext>
{
    public HumanResourcesDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<HumanResourcesDbContext>();
        HumanResourcesDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new HumanResourcesDbContext(options.Options);
    }
}
