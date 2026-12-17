using Microsoft.EntityFrameworkCore;

namespace CraftOS.Tenancy;

internal sealed record SetupDraft(Guid TenantId, Guid ActorId, Guid FlowId, long Version, string? CompanyName,
    string? LegalForm, string? Seat, string? BranchName, string? BranchCode, bool EnableNumbering, Guid? CompanyId)
{
    internal SetupDraft Close(Guid? companyId) => new(TenantId, ActorId, FlowId, checked(Version + 1),
        null, null, null, null, null, false, companyId);
}

internal static class SetupModel
{
    internal static void Configure(ModelBuilder builder) => builder.Entity<SetupDraft>(table =>
    {
        table.ToTable("setup_draft", t =>
        {
            t.HasCheckConstraint("ck_setup_version", "version > 0");
            t.HasCheckConstraint("ck_setup_state", """
                (company_name IS NULL AND legal_form IS NULL AND seat IS NULL AND branch_code IS NULL
                 AND branch_name IS NULL AND NOT enable_numbering AND (company_id IS NULL OR company_id = flow_id))
                OR (company_id IS NULL AND company_name IS NOT NULL AND legal_form IS NOT NULL AND seat IS NOT NULL
                    AND ((branch_code IS NULL AND branch_name IS NULL AND NOT enable_numbering)
                         OR (branch_code IS NOT NULL AND branch_name IS NOT NULL)))
                """);
        });
        table.HasKey(x => x.TenantId).HasName("pk_setup_draft");
        table.Property(x => x.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        table.Property(x => x.ActorId).HasColumnName("actor_id");
        table.Property(x => x.FlowId).HasColumnName("flow_id");
        table.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
        table.Property(x => x.CompanyName).HasColumnName("company_name").HasMaxLength(120);
        table.Property(x => x.LegalForm).HasColumnName("legal_form").HasMaxLength(120);
        table.Property(x => x.Seat).HasColumnName("seat").HasMaxLength(120);
        table.Property(x => x.BranchName).HasColumnName("branch_name").HasMaxLength(120);
        table.Property(x => x.BranchCode).HasColumnName("branch_code").HasMaxLength(24);
        table.Property(x => x.EnableNumbering).HasColumnName("enable_numbering");
        table.Property(x => x.CompanyId).HasColumnName("company_id");
        table.HasOne<Membership>().WithMany().HasForeignKey(x => new { x.TenantId, x.ActorId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_setup_member");
        table.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_setup_company");
    });
}
