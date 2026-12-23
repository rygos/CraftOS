using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.CRM;

internal sealed record Customer(Guid TenantId, Guid Id, string Number, string Kind, string Name, long Revision,
    bool Archived, Guid CreatorId, Guid RequestId, string RequestDigest);
internal sealed record Contact(Guid TenantId, Guid Id, string Name, string? Email, string? Phone, long Revision);
internal sealed record ContactLink(Guid TenantId, Guid CustomerId, Guid ContactId);
internal sealed record CustomerChange(Guid TenantId, Guid SubjectId, long Revision, Guid ActorId,
    string Action, DateTime OccurredAt);

public sealed class CrmDbContext(DbContextOptions<CrmDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "crm"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "crm"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("crm");
        AddressModel.Configure(builder);
        PropertyModel.Configure(builder);
        ActivityModel.Configure(builder);
        ConsolidationModel.Configure(builder);
        CrmNumberSeriesModel.Configure(builder);
        builder.Entity<Customer>(table =>
        {
            table.ToTable("customer", t =>
            {
                t.HasCheckConstraint("ck_customer_number", "number ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'");
                t.HasCheckConstraint("ck_customer_kind", "kind IN ('private','business','prospect')");
                t.HasCheckConstraint("ck_customer_name", "length(btrim(name)) > 0");
                t.HasCheckConstraint("ck_customer_revision", "revision >= 1");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_customer");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.Number).HasColumnName("number").HasMaxLength(32);
            table.Property(c => c.Kind).HasColumnName("kind").HasMaxLength(12);
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(160);
            table.Property(c => c.Revision).HasColumnName("revision").IsConcurrencyToken();
            table.Property(c => c.Archived).HasColumnName("archived");
            table.Property(c => c.CreatorId).HasColumnName("creator_id");
            table.Property(c => c.RequestId).HasColumnName("request_id");
            table.Property(c => c.RequestDigest).HasColumnName("request_digest").HasMaxLength(64);
            table.HasIndex(c => new { c.TenantId, c.Number }).IsUnique().HasDatabaseName("uq_customer_number");
            table.HasIndex(c => new { c.TenantId, c.CreatorId, c.RequestId }).IsUnique().HasDatabaseName("uq_customer_request");
            table.HasIndex(c => new { c.TenantId, c.Archived, c.Id }).HasDatabaseName("ix_customer_listing");
        });
        builder.Entity<Contact>(table =>
        {
            table.ToTable("contact", t =>
            {
                t.HasCheckConstraint("ck_contact_name", "length(btrim(name)) > 0");
                t.HasCheckConstraint("ck_contact_revision", "revision >= 1");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_contact");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(160);
            table.Property(c => c.Email).HasColumnName("email").HasMaxLength(254);
            table.Property(c => c.Phone).HasColumnName("phone").HasMaxLength(50);
            table.Property(c => c.Revision).HasColumnName("revision").IsConcurrencyToken();
        });
        builder.Entity<ContactLink>(table =>
        {
            table.ToTable("customer_contact");
            table.HasKey(c => new { c.TenantId, c.CustomerId, c.ContactId }).HasName("pk_customer_contact");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.CustomerId).HasColumnName("customer_id");
            table.Property(c => c.ContactId).HasColumnName("contact_id");
            table.HasOne<Customer>().WithMany().HasForeignKey(c => new { c.TenantId, c.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_customer_contact_customer");
            table.HasOne<Contact>().WithMany().HasForeignKey(c => new { c.TenantId, c.ContactId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_customer_contact_contact");
            table.HasIndex(c => new { c.TenantId, c.ContactId }).HasDatabaseName("ix_customer_contact_reverse");
        });
        builder.Entity<CustomerChange>(table =>
        {
            table.ToTable("change_log", t => t.HasCheckConstraint("ck_customer_change_revision", "revision >= 1"));
            table.HasKey(c => new { c.TenantId, c.SubjectId, c.Revision }).HasName("pk_crm_change");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.SubjectId).HasColumnName("subject_id");
            table.Property(c => c.Revision).HasColumnName("revision");
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.Action).HasColumnName("action").HasMaxLength(40);
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
        });
    }
}

public sealed class CrmDesignTimeFactory : IDesignTimeDbContextFactory<CrmDbContext>
{
    public CrmDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CrmDbContext>();
        CrmDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new CrmDbContext(options.Options);
    }
}
