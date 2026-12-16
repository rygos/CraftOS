using Microsoft.EntityFrameworkCore;

namespace CraftOS.Tenancy;

internal sealed record Department(Guid TenantId, Guid CompanyId, Guid Id, string Name, Guid? BranchId);
internal sealed record Team(Guid TenantId, Guid CompanyId, Guid Id, string Name, Guid? DepartmentId);

internal static class UnitModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<Department>(table =>
        {
            table.ToTable("department", t => t.HasCheckConstraint("ck_department_name", "length(btrim(name)) > 0"));
            table.HasKey(x => new { x.TenantId, x.CompanyId, x.Id }).HasName("pk_department");
            table.Property(x => x.TenantId).HasColumnName("tenant_id");
            table.Property(x => x.CompanyId).HasColumnName("company_id");
            table.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(x => x.Name).HasColumnName("name").HasMaxLength(120);
            table.Property(x => x.BranchId).HasColumnName("branch_id");
            table.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_department_company");
            table.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.BranchId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_department_branch");
            table.HasIndex(x => new { x.TenantId, x.CompanyId, x.BranchId }).HasDatabaseName("ix_department_branch");
        });
        builder.Entity<Team>(table =>
        {
            table.ToTable("team", t => t.HasCheckConstraint("ck_team_name", "length(btrim(name)) > 0"));
            table.HasKey(x => new { x.TenantId, x.CompanyId, x.Id }).HasName("pk_team");
            table.Property(x => x.TenantId).HasColumnName("tenant_id");
            table.Property(x => x.CompanyId).HasColumnName("company_id");
            table.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(x => x.Name).HasColumnName("name").HasMaxLength(120);
            table.Property(x => x.DepartmentId).HasColumnName("department_id");
            table.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_team_company");
            table.HasOne<Department>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.DepartmentId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_team_department");
            table.HasIndex(x => new { x.TenantId, x.CompanyId, x.DepartmentId }).HasDatabaseName("ix_team_department");
        });
    }
}
