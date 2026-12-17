using Microsoft.EntityFrameworkCore;

namespace CraftOS.Sales.Infrastructure;

internal sealed record QuoteRelease(Guid TenantId, Guid Id, Guid CompanyId, Guid QuoteId, long Revision,
    Guid CustomerId, Guid UserId, Guid ActorId, DateTime OccurredAt, string Reason, string Language,
    string Title, string Company, DateOnly Issued, DateOnly ValidUntil, string Publication, string Digest)
{
    public QuoteDecision? Decision { get; init; }
}

internal sealed record QuoteDecision(Guid TenantId, Guid ReleaseId, Guid CompanyId, Guid UserId,
    string State, Guid ActorId, DateTime OccurredAt, string? Reason, string? ProtectedProof);

internal static class ApprovalModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<QuoteRelease>(row =>
        {
            row.ToTable("quote_release", checks =>
            {
                checks.HasCheckConstraint("ck_release_party", "user_id <> actor_id");
                checks.HasCheckConstraint("ck_release_language", "language IN ('de','en')");
                checks.HasCheckConstraint("ck_release_date", "valid_until >= issued");
                checks.HasCheckConstraint("ck_release_reason", "length(btrim(reason)) > 0");
                checks.HasCheckConstraint("ck_release_publication",
                    "length(publication) BETWEEN 2 AND 2097152 AND digest ~ '^[0-9A-F]{64}$'");
            });
            row.HasKey(r => new { r.TenantId, r.Id }).HasName("pk_quote_release");
            row.HasAlternateKey(r => new { r.TenantId, r.Id, r.CompanyId, r.UserId }).HasName("ak_release_party");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.QuoteId, r.Revision })
                .IsUnique().HasDatabaseName("ux_release_revision");
            row.HasIndex(r => new { r.TenantId, r.UserId, r.Id }).HasDatabaseName("ix_release_recipient");
            row.HasOne<QuoteRecord>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.QuoteId, r.Revision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_release_revision");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.QuoteId).HasColumnName("quote_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.UserId).HasColumnName("user_id");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
            row.Property(r => r.Reason).HasMaxLength(240).HasColumnName("reason");
            row.Property(r => r.Language).HasMaxLength(2).HasColumnName("language");
            row.Property(r => r.Title).HasMaxLength(140).HasColumnName("title");
            row.Property(r => r.Company).HasColumnName("company");
            row.Property(r => r.Issued).HasColumnName("issued");
            row.Property(r => r.ValidUntil).HasColumnName("valid_until");
            row.Property(r => r.Publication).HasColumnName("publication");
            row.Property(r => r.Digest).HasMaxLength(64).HasColumnName("digest");
        });
        builder.Entity<QuoteDecision>(row =>
        {
            row.ToTable("quote_decision", checks => checks.HasCheckConstraint("ck_quote_decision", """
                (state = 'withdrawn' AND actor_id <> user_id AND reason IS NOT NULL AND length(btrim(reason)) > 0
                    AND protected_proof IS NULL)
                OR (state = 'accepted' AND actor_id = user_id AND reason IS NULL AND protected_proof IS NOT NULL
                    AND length(protected_proof) BETWEEN 64 AND 262144)
                """));
            row.HasKey(d => new { d.TenantId, d.ReleaseId }).HasName("pk_quote_decision");
            row.HasOne<QuoteRelease>().WithOne(r => r.Decision)
                .HasPrincipalKey<QuoteRelease>(r => new { r.TenantId, r.Id, r.CompanyId, r.UserId })
                .HasForeignKey<QuoteDecision>(d => new { d.TenantId, d.ReleaseId, d.CompanyId, d.UserId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_decision_recipient");
            row.Property(d => d.TenantId).HasColumnName("tenant_id");
            row.Property(d => d.ReleaseId).HasColumnName("release_id");
            row.Property(d => d.CompanyId).HasColumnName("company_id");
            row.Property(d => d.UserId).HasColumnName("user_id");
            row.Property(d => d.State).HasMaxLength(12).HasColumnName("state");
            row.Property(d => d.ActorId).HasColumnName("actor_id");
            row.Property(d => d.OccurredAt).HasColumnName("occurred_at");
            row.Property(d => d.Reason).HasMaxLength(240).HasColumnName("reason");
            row.Property(d => d.ProtectedProof).HasMaxLength(262144).HasColumnName("protected_proof");
        });
    }
}
