using Microsoft.EntityFrameworkCore;

namespace CraftOS.Tenancy;

internal sealed record CompanyModule(Guid TenantId, Guid CompanyId, string Code, bool Enabled);
internal sealed record Letterhead(Guid TenantId, Guid CompanyId, Guid Id, string Lines);
internal sealed record NumberSeries(Guid TenantId, Guid CompanyId, Guid Id, string Prefix, long Next,
    Guid LetterheadId, string Profile);
internal sealed record NumberEdition(Guid TenantId, Guid CompanyId, Guid SeriesId, long Revision,
    long Next, Guid LetterheadId, string Profile, string Evidence, string Review,
    string Mode, string Separator, int Digits, string? ChangeReason);
internal sealed record CompanyDocument(Guid TenantId, Guid CompanyId, Guid Id, Guid SeriesId, Guid RequestId,
    long Sequence, DateOnly DocumentDate, string Title, decimal NetAmount, decimal TaxAmount, decimal GrossAmount,
    string Currency, string Snapshot);

internal static class SettingsModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<CompanyModule>(table =>
        {
            table.ToTable("company_module");
            table.HasKey(m => new { m.TenantId, m.CompanyId, m.Code }).HasName("pk_company_module");
            table.Property(m => m.TenantId).HasColumnName("tenant_id");
            table.Property(m => m.CompanyId).HasColumnName("company_id");
            table.Property(m => m.Code).HasColumnName("code").HasMaxLength(8);
            table.Property(m => m.Enabled).HasColumnName("enabled");
            table.HasOne<Company>().WithMany().HasForeignKey(m => new { m.TenantId, m.CompanyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_company_module_company");
        });
        builder.Entity<Letterhead>(table =>
        {
            table.ToTable("letterhead", t => t.HasCheckConstraint("ck_letterhead_text", "length(btrim(lines)) > 0"));
            table.HasKey(h => new { h.TenantId, h.CompanyId, h.Id }).HasName("pk_letterhead");
            table.Property(h => h.TenantId).HasColumnName("tenant_id");
            table.Property(h => h.CompanyId).HasColumnName("company_id");
            table.Property(h => h.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(h => h.Lines).HasColumnName("lines").HasMaxLength(600);
            table.HasOne<Company>().WithMany().HasForeignKey(h => new { h.TenantId, h.CompanyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_letterhead_company");
        });
        builder.Entity<NumberSeries>(table =>
        {
            table.ToTable("number_series", t =>
            {
                t.HasCheckConstraint("ck_series_counter", "next_number BETWEEN 1 AND 1000000000");
                t.HasCheckConstraint("ck_series_prefix", "prefix ~ '^[A-Z][A-Z0-9-]{0,15}$'");
            });
            table.HasKey(s => new { s.TenantId, s.CompanyId, s.Id }).HasName("pk_number_series");
            table.Property(s => s.TenantId).HasColumnName("tenant_id");
            table.Property(s => s.CompanyId).HasColumnName("company_id");
            table.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(s => s.Prefix).HasColumnName("prefix").HasMaxLength(16);
            table.Property(s => s.Next).HasColumnName("next_number").IsConcurrencyToken();
            table.Property(s => s.LetterheadId).HasColumnName("letterhead_id");
            table.Property(s => s.Profile).HasColumnName("profile").HasMaxLength(32);
            table.HasIndex(s => new { s.TenantId, s.CompanyId, s.Prefix }).IsUnique().HasDatabaseName("uq_series_prefix");
            table.HasOne<Letterhead>().WithMany().HasForeignKey(s => new { s.TenantId, s.CompanyId, s.LetterheadId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_series_letterhead");
        });
        builder.Entity<NumberEdition>(table =>
        {
            table.ToTable("number_edition", t => t.HasCheckConstraint("ck_edition_numbering",
                "mode IN ('automatic','manual') AND separator IN ('-','.') AND digits BETWEEN 1 AND 9 " +
                "AND ((change_reason IS NULL AND mode = 'automatic' AND separator = '-' AND digits = 6) " +
                "OR (change_reason IS NOT NULL AND length(btrim(change_reason)) > 0))"));
            table.Property(s => s.Mode).HasColumnName("mode").HasMaxLength(9).HasDefaultValue("automatic");
            table.Property(s => s.Separator).HasColumnName("separator").HasMaxLength(1).HasDefaultValue("-");
            table.Property(s => s.Digits).HasColumnName("digits").HasDefaultValue(6);
            table.Property(s => s.ChangeReason).HasColumnName("change_reason").HasMaxLength(120);
            table.HasKey(s => new { s.TenantId, s.CompanyId, s.SeriesId, s.Revision }).HasName("pk_number_edition");
            table.Property(s => s.TenantId).HasColumnName("tenant_id");
            table.Property(s => s.CompanyId).HasColumnName("company_id");
            table.Property(s => s.SeriesId).HasColumnName("series_id");
            table.Property(s => s.Revision).HasColumnName("revision");
            table.Property(s => s.Next).HasColumnName("next_number");
            table.Property(s => s.LetterheadId).HasColumnName("letterhead_id");
            table.Property(s => s.Profile).HasColumnName("profile").HasMaxLength(32);
            table.Property(s => s.Evidence).HasColumnName("evidence").HasMaxLength(128);
            table.Property(s => s.Review).HasColumnName("review").HasMaxLength(32);
            table.HasOne<NumberSeries>().WithMany().HasForeignKey(s => new { s.TenantId, s.CompanyId, s.SeriesId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_edition_series");
            table.HasOne<Letterhead>().WithMany().HasForeignKey(s => new { s.TenantId, s.CompanyId, s.LetterheadId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_edition_letterhead");
        });
        builder.Entity<CompanyDocument>(table =>
        {
            table.ToTable("company_document", t =>
            {
                t.HasCheckConstraint("ck_document_number", "sequence_number BETWEEN 1 AND 999999999");
                t.HasCheckConstraint("ck_document_value",
                    "net_amount BETWEEN 0.01 AND 999999999.99 AND tax_amount >= 0 AND gross_amount = net_amount + tax_amount");
                t.HasCheckConstraint("ck_document_currency", "currency = 'EUR'");
            });
            table.HasKey(d => new { d.TenantId, d.CompanyId, d.Id }).HasName("pk_company_document");
            table.Property(d => d.TenantId).HasColumnName("tenant_id");
            table.Property(d => d.CompanyId).HasColumnName("company_id");
            table.Property(d => d.Id).HasColumnName("id").ValueGeneratedNever();
            table.Property(d => d.SeriesId).HasColumnName("series_id");
            table.Property(d => d.RequestId).HasColumnName("request_id");
            table.Property(d => d.Sequence).HasColumnName("sequence_number");
            table.Property(d => d.DocumentDate).HasColumnName("document_date");
            table.Property(d => d.Title).HasColumnName("title").HasMaxLength(120);
            table.Property(d => d.NetAmount).HasColumnName("net_amount").HasPrecision(11, 2);
            table.Property(d => d.TaxAmount).HasColumnName("tax_amount").HasPrecision(11, 2);
            table.Property(d => d.GrossAmount).HasColumnName("gross_amount").HasPrecision(12, 2);
            table.Property(d => d.Currency).HasColumnName("currency").HasMaxLength(3);
            table.Property(d => d.Snapshot).HasColumnName("snapshot").HasColumnType("jsonb");
            table.HasIndex(d => new { d.TenantId, d.CompanyId, d.SeriesId, d.Sequence })
                .IsUnique().HasDatabaseName("uq_document_number");
            table.HasIndex(d => new { d.TenantId, d.CompanyId, d.RequestId })
                .IsUnique().HasDatabaseName("uq_document_request");
            table.HasOne<NumberSeries>().WithMany().HasForeignKey(d => new { d.TenantId, d.CompanyId, d.SeriesId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_document_series");
        });
    }
}
