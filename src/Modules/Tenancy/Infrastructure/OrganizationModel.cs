using Microsoft.EntityFrameworkCore;

namespace CraftOS.Tenancy;

internal sealed record CompanyGroup(Guid TenantId, Guid Id, string Name);
internal sealed record Company(Guid TenantId, Guid Id, string Name, Guid? GroupId);
internal sealed record CompanyProfile(Guid TenantId, Guid CompanyId, string LegalForm, string Seat);
internal sealed record CompanyAccess(Guid TenantId, Guid CompanyId, Guid UserId,
    string LegalFormAccess = "read", string SeatAccess = "read");
internal sealed record Branch(Guid TenantId, Guid CompanyId, Guid Id, string Code, string Name);

internal static class OrganizationModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<CompanyGroup>(table =>
        {
            table.ToTable("company_group", t => t.HasCheckConstraint("ck_group_name", "length(btrim(name)) > 0"));
            table.HasKey(x => new { x.TenantId, x.Id }).HasName("pk_company_group");
            table.Property(x => x.TenantId).HasColumnName("tenant_id");
            table.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(x => x.Name).HasColumnName("name").HasMaxLength(120);
            table.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_group_tenant");
        });
        builder.Entity<Company>(table =>
        {
            table.ToTable("company", t => t.HasCheckConstraint("ck_company_name", "length(btrim(name)) > 0"));
            table.HasKey(x => new { x.TenantId, x.Id }).HasName("pk_company");
            table.Property(x => x.TenantId).HasColumnName("tenant_id");
            table.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(x => x.Name).HasColumnName("name").HasMaxLength(120);
            table.Property(x => x.GroupId).HasColumnName("group_id");
            table.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_company_tenant");
            table.HasOne<CompanyGroup>().WithMany().HasForeignKey(x => new { x.TenantId, x.GroupId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_company_group");
            table.HasIndex(x => new { x.TenantId, x.GroupId }).HasDatabaseName("ix_company_group");
        });
        builder.Entity<CompanyProfile>(table =>
        {
            table.ToTable("company_profile", t => t.HasCheckConstraint("ck_profile_fields",
                "length(btrim(legal_form)) > 0 AND length(btrim(seat)) > 0"));
            table.HasKey(x => new { x.TenantId, x.CompanyId }).HasName("pk_company_profile");
            table.Property(x => x.TenantId).HasColumnName("tenant_id");
            table.Property(x => x.CompanyId).HasColumnName("company_id");
            table.Property(x => x.LegalForm).HasColumnName("legal_form").HasMaxLength(120);
            table.Property(x => x.Seat).HasColumnName("seat").HasMaxLength(120);
            table.HasOne<Company>().WithOne().HasForeignKey<CompanyProfile>(x => new { x.TenantId, x.CompanyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_profile_company");
        });
        builder.Entity<CompanyAccess>(table =>
        {
            table.ToTable("company_access", t => t.HasCheckConstraint("ck_company_field_access",
                "legal_form_access IN ('hidden','read','edit') AND seat_access IN ('hidden','read','edit')"));
            table.Property(x => x.LegalFormAccess).HasColumnName("legal_form_access").HasMaxLength(6).HasDefaultValue("read");
            table.Property(x => x.SeatAccess).HasColumnName("seat_access").HasMaxLength(6).HasDefaultValue("read");
            table.HasKey(x => new { x.TenantId, x.CompanyId, x.UserId }).HasName("pk_company_access");
            table.Property(x => x.TenantId).HasColumnName("tenant_id");
            table.Property(x => x.CompanyId).HasColumnName("company_id");
            table.Property(x => x.UserId).HasColumnName("user_id");
            table.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_access_company");
            table.HasOne<Membership>().WithMany().HasForeignKey(x => new { x.TenantId, x.UserId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_access_membership");
            table.HasIndex(x => new { x.TenantId, x.UserId }).HasDatabaseName("ix_access_member");
        });
        builder.Entity<Branch>(table =>
        {
            table.ToTable("branch", t =>
            {
                t.HasCheckConstraint("ck_branch_name", "length(btrim(name)) > 0");
                t.HasCheckConstraint("ck_branch_code", "code ~ '^[A-Z0-9_-]{1,24}$'");
            });
            table.HasKey(x => new { x.TenantId, x.CompanyId, x.Id }).HasName("pk_branch");
            table.Property(x => x.TenantId).HasColumnName("tenant_id");
            table.Property(x => x.CompanyId).HasColumnName("company_id");
            table.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(x => x.Code).HasColumnName("code").HasMaxLength(24);
            table.Property(x => x.Name).HasColumnName("name").HasMaxLength(120);
            table.HasIndex(x => new { x.TenantId, x.CompanyId, x.Code }).IsUnique().HasDatabaseName("uq_branch_code");
            table.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_branch_company");
        });
    }
}
