using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CraftOS.CRM;

internal sealed record CrmSeriesEdition(Guid TenantId, string Kind, long Revision, string Mode,
    string Pattern, int Digits, long StartFloor, Guid ActorId, string Reason, DateTime OccurredAt);
internal sealed record CrmSeriesFloor(Guid TenantId, string Kind, long Revision, long Next);
internal sealed record CustomerNumberClaim(Guid TenantId, string Number, Guid CustomerId, string Origin,
    Guid? ActorId, DateTime OccurredAt, string Kind, long? Sequence, long? Edition);
internal sealed record PropertyNumberClaim(Guid TenantId, string Number, Guid PropertyId, string Origin,
    Guid? ActorId, DateTime OccurredAt, string Kind, long? Sequence, long? Edition);
internal sealed record PropertyCreateReceipt(Guid TenantId, Guid ActorId, Guid RequestId, Guid MembershipId,
    Guid CustomerId, Guid PropertyId, string Digest);

internal static class CrmNumberSeriesModel
{
    private const string NumberCheck = "number ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'";
    private const string OriginCheck = "origin IN ('legacy_current','manual','automatic','import') AND ((origin = 'legacy_current') = (actor_id IS NULL))";
    private const string SequenceCheck = "(origin = 'automatic' AND sequence IS NOT NULL AND edition IS NOT NULL AND sequence BETWEEN 1 AND 999999999999 AND edition >= 1) OR (origin <> 'automatic' AND sequence IS NULL AND edition IS NULL)";

    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<CrmSeriesEdition>(row =>
        {
            row.ToTable("number_series_edition", table =>
            {
                table.HasCheckConstraint("ck_crm_series_kind", "kind IN ('customer','property')");
                table.HasCheckConstraint("ck_crm_series_mode", "mode IN ('manual','automatic')");
                table.HasCheckConstraint("ck_crm_series_revision", "revision >= 1");
                table.HasCheckConstraint("ck_crm_series_format", "digits BETWEEN 1 AND 12 AND replace(pattern, '{NR}', '999999999999') ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$' AND length(pattern)-length(replace(pattern,'{NR}',''))=4");
                table.HasCheckConstraint("ck_crm_series_start", "start_floor BETWEEN 1 AND 1000000000000 AND (mode = 'manual' OR start_floor <= 999999999999)");
                table.HasCheckConstraint("ck_crm_series_reason", "length(btrim(reason)) > 0");
            });
            row.HasKey(x => new { x.TenantId, x.Kind, x.Revision }).HasName("pk_crm_series_edition");
            row.Property(x => x.TenantId).HasColumnName("tenant_id");
            row.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(8);
            row.Property(x => x.Revision).HasColumnName("revision");
            row.Property(x => x.Mode).HasColumnName("mode").HasMaxLength(9);
            row.Property(x => x.Pattern).HasColumnName("pattern").HasMaxLength(40);
            row.Property(x => x.Digits).HasColumnName("digits");
            row.Property(x => x.StartFloor).HasColumnName("start_floor");
            row.Property(x => x.ActorId).HasColumnName("actor_id");
            row.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(240);
            row.Property(x => x.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<CrmSeriesFloor>(row =>
        {
            row.ToTable("number_series_floor", table => table.HasCheckConstraint("ck_crm_series_next", "next BETWEEN 1 AND 1000000000000"));
            row.HasKey(x => new { x.TenantId, x.Kind }).HasName("pk_crm_series_floor");
            row.Property(x => x.TenantId).HasColumnName("tenant_id");
            row.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(8);
            row.Property(x => x.Revision).HasColumnName("revision").IsConcurrencyToken();
            row.Property(x => x.Next).HasColumnName("next").IsConcurrencyToken();
            row.HasOne<CrmSeriesEdition>().WithMany().HasForeignKey(x => new { x.TenantId, x.Kind, x.Revision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_crm_series_floor_edition");
        });
        builder.Entity<CustomerNumberClaim>(row =>
        {
            row.ToTable("customer_number_claim", table =>
            {
                table.HasCheckConstraint("ck_customer_claim_number", NumberCheck);
                table.HasCheckConstraint("ck_customer_claim_origin", OriginCheck);
                table.HasCheckConstraint("ck_customer_claim_sequence", SequenceCheck);
                table.HasCheckConstraint("ck_customer_claim_kind", "kind = 'customer'");
            });
            row.HasKey(x => new { x.TenantId, x.Number }).HasName("pk_customer_number_claim");
            row.HasAlternateKey(x => new { x.TenantId, x.Number, x.CustomerId }).HasName("ak_customer_claim_subject");
            row.Property(x => x.TenantId).HasColumnName("tenant_id");
            row.Property(x => x.Number).HasColumnName("number").HasMaxLength(32);
            row.Property(x => x.CustomerId).HasColumnName("customer_id");
            Claim(row.Property(x => x.Origin), row.Property(x => x.ActorId), row.Property(x => x.OccurredAt),
                row.Property(x => x.Kind), row.Property(x => x.Sequence), row.Property(x => x.Edition));
            row.HasIndex(x => new { x.TenantId, x.CustomerId }).HasDatabaseName("ix_customer_claim_subject");
            row.HasIndex(x => new { x.TenantId, x.Sequence }).IsUnique().HasFilter("sequence IS NOT NULL").HasDatabaseName("uq_customer_claim_sequence");
            row.HasOne<Customer>().WithMany().HasForeignKey(x => new { x.TenantId, x.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_customer_claim_root");
            row.HasOne<CrmSeriesEdition>().WithMany().HasForeignKey(x => new { x.TenantId, x.Kind, x.Edition })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_customer_claim_edition");
        });
        builder.Entity<PropertyNumberClaim>(row =>
        {
            row.ToTable("property_number_claim", table =>
            {
                table.HasCheckConstraint("ck_property_claim_number", NumberCheck);
                table.HasCheckConstraint("ck_property_claim_origin", OriginCheck + " AND origin <> 'import'");
                table.HasCheckConstraint("ck_property_claim_sequence", SequenceCheck);
                table.HasCheckConstraint("ck_property_claim_kind", "kind = 'property'");
            });
            row.HasKey(x => new { x.TenantId, x.Number }).HasName("pk_property_number_claim");
            row.HasAlternateKey(x => new { x.TenantId, x.Number, x.PropertyId }).HasName("ak_property_claim_subject");
            row.Property(x => x.TenantId).HasColumnName("tenant_id");
            row.Property(x => x.Number).HasColumnName("number").HasMaxLength(32);
            row.Property(x => x.PropertyId).HasColumnName("property_id");
            Claim(row.Property(x => x.Origin), row.Property(x => x.ActorId), row.Property(x => x.OccurredAt),
                row.Property(x => x.Kind), row.Property(x => x.Sequence), row.Property(x => x.Edition));
            row.HasIndex(x => new { x.TenantId, x.PropertyId }).HasDatabaseName("ix_property_claim_subject");
            row.HasIndex(x => new { x.TenantId, x.Sequence }).IsUnique().HasFilter("sequence IS NOT NULL").HasDatabaseName("uq_property_claim_sequence");
            row.HasOne<Estate>().WithMany().HasForeignKey(x => new { x.TenantId, x.PropertyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_property_claim_root");
            row.HasOne<CrmSeriesEdition>().WithMany().HasForeignKey(x => new { x.TenantId, x.Kind, x.Edition })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_property_claim_edition");
        });
        builder.Entity<PropertyCreateReceipt>(row =>
        {
            row.ToTable("property_create_receipt", table =>
                table.HasCheckConstraint("ck_property_create_digest", "digest ~ '^[A-F0-9]{64}$' AND request_id <> '00000000-0000-0000-0000-000000000000'::uuid"));
            row.HasKey(x => new { x.TenantId, x.ActorId, x.RequestId }).HasName("pk_property_create_receipt");
            row.Property(x => x.TenantId).HasColumnName("tenant_id");
            row.Property(x => x.ActorId).HasColumnName("actor_id");
            row.Property(x => x.RequestId).HasColumnName("request_id");
            row.Property(x => x.MembershipId).HasColumnName("membership_id");
            row.Property(x => x.CustomerId).HasColumnName("customer_id");
            row.Property(x => x.PropertyId).HasColumnName("property_id");
            row.Property(x => x.Digest).HasColumnName("digest").HasMaxLength(64);
            row.HasIndex(x => new { x.TenantId, x.PropertyId }).IsUnique().HasDatabaseName("uq_property_request_root");
            row.HasOne<Estate>().WithMany().HasForeignKey(x => new { x.TenantId, Id = x.PropertyId, x.CustomerId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_property_request_root");
        });
    }

    private static void Claim(PropertyBuilder<string> origin, PropertyBuilder<Guid?> actor,
        PropertyBuilder<DateTime> occurred, PropertyBuilder<string> kind, PropertyBuilder<long?> sequence, PropertyBuilder<long?> edition)
    {
        origin.HasColumnName("origin").HasMaxLength(16);
        actor.HasColumnName("actor_id");
        occurred.HasColumnName("occurred_at");
        kind.HasColumnName("kind").HasMaxLength(8);
        sequence.HasColumnName("sequence");
        edition.HasColumnName("edition");
    }
}
