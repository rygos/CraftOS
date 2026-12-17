using Microsoft.EntityFrameworkCore;

namespace CraftOS.Documents;

internal sealed record FormEdition(Guid TenantId, Guid CompanyId, Guid Id, long Edition, string Name, Guid LetterheadId,
    string Brand, string Color, string Body, string? Logo, Guid ActorId, DateTime PublishedAt);
internal sealed record FormField(Guid TenantId, Guid CompanyId, string Code, long Edition, string Label,
    string Value, string Access, Guid ActorId, DateTime PublishedAt);

internal static class TemplateModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<FormEdition>(t =>
        {
            t.ToTable("form_edition", checks =>
            {
                checks.HasCheckConstraint("ck_form_edition_number", "edition >= 1");
                checks.HasCheckConstraint("ck_form_edition_name", "length(btrim(name)) > 0 AND length(btrim(brand)) > 0");
                checks.HasCheckConstraint("ck_form_edition_body", "length(btrim(body)) > 0");
                checks.HasCheckConstraint("ck_form_edition_logo", "logo IS NULL OR length(logo) = 92160");
                checks.HasCheckConstraint("ck_form_edition_color", "color IN ('teal','blue','brick','graphite')");
            });
            t.HasKey(r => new { r.TenantId, r.CompanyId, r.Id, r.Edition }).HasName("pk_form_edition");
            t.Property(r => r.TenantId).HasColumnName("tenant_id");
            t.Property(r => r.CompanyId).HasColumnName("company_id");
            t.Property(r => r.Id).HasColumnName("id");
            t.Property(r => r.Edition).HasColumnName("edition");
            t.Property(r => r.Name).HasColumnName("name").HasMaxLength(100);
            t.Property(r => r.LetterheadId).HasColumnName("letterhead_id");
            t.Property(r => r.Logo).HasColumnName("logo").HasMaxLength(92160);
            t.Property(r => r.Brand).HasColumnName("brand").HasMaxLength(48);
            t.Property(r => r.Color).HasColumnName("color").HasMaxLength(16);
            t.Property(r => r.Body).HasColumnName("body").HasMaxLength(6000);
            t.Property(r => r.ActorId).HasColumnName("actor_id");
            t.Property(r => r.PublishedAt).HasColumnName("published_at");
        });
        builder.Entity<FormField>(t =>
        {
            t.ToTable("form_field", checks =>
            {
                checks.HasCheckConstraint("ck_form_field_number", "edition >= 1");
                checks.HasCheckConstraint("ck_form_field_code", "code ~ '^[A-Z][A-Z0-9_]{0,29}$'");
                checks.HasCheckConstraint("ck_form_field_value", "length(btrim(label)) > 0 AND length(btrim(value)) > 0");
                checks.HasCheckConstraint("ck_form_field_access", "access IN ('released','restricted','blocked')");
            });
            t.HasKey(r => new { r.TenantId, r.CompanyId, r.Code, r.Edition }).HasName("pk_form_field");
            t.Property(r => r.TenantId).HasColumnName("tenant_id");
            t.Property(r => r.CompanyId).HasColumnName("company_id");
            t.Property(r => r.Code).HasColumnName("code").HasMaxLength(30);
            t.Property(r => r.Edition).HasColumnName("edition");
            t.Property(r => r.Label).HasColumnName("label").HasMaxLength(80);
            t.Property(r => r.Value).HasColumnName("value").HasMaxLength(240);
            t.Property(r => r.Access).HasColumnName("access").HasMaxLength(12);
            t.Property(r => r.ActorId).HasColumnName("actor_id");
            t.Property(r => r.PublishedAt).HasColumnName("published_at");
        });
    }
}
