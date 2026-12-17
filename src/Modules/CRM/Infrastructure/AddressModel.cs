using Microsoft.EntityFrameworkCore;

namespace CraftOS.CRM;

internal sealed record CustomerAddress(Guid TenantId, Guid CustomerId, Guid Id, string Kind, string Street, string PostalCode,
    string City, string Country, long Revision);
internal sealed record SelectedAddress(Guid TenantId, Guid CustomerId, string Kind, Guid AddressId);
internal sealed record CustomerParty(Guid TenantId, Guid CustomerId, string Role, Guid PartyId);

internal static class AddressModel
{
    private const string Kinds = "kind IN ('billing','delivery','property','site')";

    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<CustomerAddress>(table =>
        {
            table.ToTable("address", t =>
            {
                t.HasCheckConstraint("ck_address_kind", Kinds);
                t.HasCheckConstraint("ck_address_fields", "length(btrim(street)) > 0 AND length(btrim(city)) > 0 " +
                    "AND length(btrim(postal_code)) > 0 AND country ~ '^[A-Z]{2}$' AND revision >= 1");
            });
            table.HasKey(a => new { a.TenantId, a.Id }).HasName("pk_address");
            table.HasAlternateKey(a => new { a.TenantId, a.CustomerId, a.Kind, a.Id }).HasName("uq_address_kind");
            table.HasOne<Customer>().WithMany().HasForeignKey(a => new { a.TenantId, a.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_address_customer");
            table.Property(a => a.TenantId).HasColumnName("tenant_id");
            table.Property(a => a.CustomerId).HasColumnName("customer_id");
            table.Property(a => a.Id).HasColumnName("id");
            table.Property(a => a.Kind).HasColumnName("kind").HasMaxLength(12);
            table.Property(a => a.Street).HasColumnName("street").HasMaxLength(160);
            table.Property(a => a.PostalCode).HasColumnName("postal_code").HasMaxLength(20);
            table.Property(a => a.City).HasColumnName("city").HasMaxLength(100);
            table.Property(a => a.Country).HasColumnName("country").HasMaxLength(2);
            table.Property(a => a.Revision).HasColumnName("revision").IsConcurrencyToken();
        });
        builder.Entity<SelectedAddress>(table =>
        {
            table.ToTable("selected_address");
            table.HasKey(a => new { a.TenantId, a.CustomerId, a.Kind }).HasName("pk_selected_address");
            table.HasOne<CustomerAddress>().WithMany()
                .HasForeignKey(a => new { a.TenantId, a.CustomerId, a.Kind, a.AddressId })
                .HasPrincipalKey(a => new { a.TenantId, a.CustomerId, a.Kind, a.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_selected_address");
            table.Property(a => a.TenantId).HasColumnName("tenant_id");
            table.Property(a => a.CustomerId).HasColumnName("customer_id");
            table.Property(a => a.Kind).HasColumnName("kind").HasMaxLength(12);
            table.Property(a => a.AddressId).HasColumnName("address_id");
            table.HasIndex(a => new { a.TenantId, a.CustomerId, a.Kind, a.AddressId })
                .HasDatabaseName("ix_selected_address_match");
        });
        builder.Entity<CustomerParty>(table =>
        {
            table.ToTable("customer_party", t => t.HasCheckConstraint("ck_customer_party_role",
                "role IN ('principal','owner','recipient')"));
            table.HasKey(p => new { p.TenantId, p.CustomerId, p.Role }).HasName("pk_customer_party");
            table.HasOne<Customer>().WithMany().HasForeignKey(p => new { p.TenantId, p.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_party_customer");
            table.HasOne<Customer>().WithMany().HasForeignKey(p => new { p.TenantId, p.PartyId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_party_target");
            table.Property(p => p.TenantId).HasColumnName("tenant_id");
            table.Property(p => p.CustomerId).HasColumnName("customer_id");
            table.Property(p => p.Role).HasColumnName("role").HasMaxLength(12);
            table.Property(p => p.PartyId).HasColumnName("party_id");
            table.HasIndex(p => new { p.TenantId, p.PartyId }).HasDatabaseName("ix_customer_party_target");
        });
    }
}
