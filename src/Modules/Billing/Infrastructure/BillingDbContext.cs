using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.Billing.Infrastructure;

internal sealed record CompanyRule(Guid TenantId, Guid CompanyId, long Revision, DateOnly Effective, string Content,
    Guid ActorId, DateTime OccurredAt);
internal sealed record RecipientRoute(Guid TenantId, Guid CompanyId, Guid CustomerId, long Revision, string Content,
    Guid ActorId, DateTime OccurredAt);
internal sealed record InvoiceStep(Guid TenantId, Guid CompanyId, Guid FileId, long Revision, Guid CustomerId,
    Guid OrderId, Guid? RequestId, string Kind, string Status, string Content, string Digest,
    Guid ActorId, DateTime OccurredAt);
internal sealed record IssuedInvoice(Guid TenantId, Guid CompanyId, Guid Id, Guid FileId, long Revision, Guid OrderId,
    string Purpose, DateOnly ServiceDate, long Sequence, string Number, string Content, string Format, byte[] Original,
    string Digest, Guid ActorId, DateTime OccurredAt, Guid? SourceId = null);
internal sealed record PaymentActivity(Guid TenantId, Guid CompanyId, Guid InvoiceId, long Revision, Guid Id,
    Guid? RequestId, string Kind, string? Channel, string? Reference, Guid? IntentId, string RequestDigest,
    string Content, Guid ActorId, DateTime OccurredAt);
internal sealed record PaymentEntry(Guid TenantId, Guid CompanyId, Guid Id, Guid InvoiceId, Guid RequestId,
    string Reference, DateOnly PaidOn, decimal Amount, string Digest, Guid ActorId, DateTime OccurredAt);
internal sealed record DispatchAttempt(Guid TenantId, Guid CompanyId, Guid InvoiceId, int Attempt, string Status,
    Guid ActorId, DateTime OccurredAt);
internal sealed record TestEnvelope(Guid TenantId, Guid CompanyId, Guid InvoiceId, Guid ReceiptId, string Channel,
    string Destination, string Digest, byte[] Original, Guid ActorId, DateTime OccurredAt);

internal sealed record ElectronicCopy(Guid TenantId, Guid CompanyId, Guid InvoiceId, string Number, string Profile,
    string Digest, string XmlDigest, byte[] Original, Guid ActorId, DateTime OccurredAt);
internal sealed record IncomingInvoice(Guid TenantId, Guid CompanyId, Guid Id, string Format, string Status, string Reason,
    string? BusinessKey, string? Number, string? Seller, string? Payable, string Digest, string? XmlDigest,
    byte[] Original, string Content, string Rules, Guid ActorId, DateTime OccurredAt);
internal sealed record PurchaseHandoff(Guid TenantId, Guid CompanyId, Guid Id, Guid IncomingId, string Status,
    string Digest, string Content, Guid ActorId, DateTime OccurredAt);

public sealed class BillingDbContext(DbContextOptions<BillingDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "billing"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "billing"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("billing");
        builder.Entity<CompanyRule>(row =>
        {
            row.ToTable("company_rule", t => t.HasCheckConstraint("ck_billing_rule", "revision >= 1 AND length(content) > 2"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Revision }).HasName("pk_billing_rule");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Effective).HasColumnName("effective");
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(65536);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<RecipientRoute>(row =>
        {
            row.ToTable("recipient_route", t => t.HasCheckConstraint("ck_billing_route", "revision >= 1 AND length(content) > 2"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.CustomerId, r.Revision }).HasName("pk_billing_route");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(65536);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<InvoiceStep>(row =>
        {
            row.ToTable("invoice_step", t =>
            {
                t.HasCheckConstraint("ck_billing_step", "revision >= 1 AND length(content) > 2 AND " +
                    "digest ~ '^[0-9A-F]{64}$' AND (request_id IS NOT NULL) = (revision = 1)");
                t.HasCheckConstraint("ck_billing_action", "kind IN ('draft','edit','submit','approve','reject','issue','pause','resume','cancel','replace','withdraw') " +
                    "AND status IN ('draft','submitted','approved','rejected','issued','active','paused','cancelled')");
            });
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.FileId, r.Revision }).HasName("pk_billing_step");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.ActorId, r.RequestId }).HasFilter("request_id IS NOT NULL")
                .IsUnique().HasDatabaseName("ux_billing_request");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.OrderId, r.Revision }).HasDatabaseName("ix_billing_order");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.FileId).HasColumnName("file_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.CustomerId).HasColumnName("customer_id");
            row.Property(r => r.OrderId).HasColumnName("order_id");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.Kind).HasColumnName("kind").HasMaxLength(16);
            row.Property(r => r.Status).HasColumnName("status").HasMaxLength(16);
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(2097152);
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<IssuedInvoice>(row =>
        {
            row.ToTable("issued_invoice", t =>
            {
                t.HasCheckConstraint("ck_billing_original", "sequence > 0 AND length(content) > 2 AND " +
                    "digest ~ '^[0-9A-F]{64}$' AND octet_length(original) BETWEEN 1 AND 8388608 AND format IN ('pdf','ubl')");
                t.HasCheckConstraint("ck_billing_purpose", "purpose IN ('standard','recurring','advance','instalment'," +
                    "'partial','final','cancellation','replacement') AND " +
                    "((purpose IN ('cancellation','replacement')) = (source_id IS NOT NULL)) AND source_id IS DISTINCT FROM id");
            });
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id }).HasName("pk_issued_invoice");
            row.HasAlternateKey(r => new { r.TenantId, r.CompanyId, r.FileId, r.Id }).HasName("uk_billing_file_original");
            row.HasOne<IssuedInvoice>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.CompanyId, r.FileId, r.SourceId })
                .HasPrincipalKey(r => new { r.TenantId, r.CompanyId, r.FileId, r.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_billing_correction");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.FileId, r.SourceId, r.Purpose })
                .HasFilter("source_id IS NOT NULL").IsUnique().HasDatabaseName("ux_billing_correction");
            row.Property(r => r.SourceId).HasColumnName("source_id");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Number }).IsUnique().HasDatabaseName("ux_billing_number");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Sequence }).IsUnique().HasDatabaseName("ux_billing_sequence");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.OrderId }).HasFilter("purpose = 'standard'")
                .IsUnique().HasDatabaseName("ux_billing_standard");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.OrderId, r.ServiceDate })
                .HasFilter("purpose = 'recurring'").IsUnique().HasDatabaseName("ux_billing_cycle");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.FileId, r.Revision })
                .HasFilter("purpose <> 'recurring'").IsUnique().HasDatabaseName("ux_billing_issue_version");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.OrderId, r.Purpose })
                .HasFilter("purpose IN ('advance','final')").IsUnique().HasDatabaseName("ux_billing_ends");
            row.HasOne<InvoiceStep>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.CompanyId, r.FileId, r.Revision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_billing_basis");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.FileId).HasColumnName("file_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.OrderId).HasColumnName("order_id");
            row.Property(r => r.Purpose).HasColumnName("purpose").HasMaxLength(16);
            row.Property(r => r.ServiceDate).HasColumnName("service_date");
            row.Property(r => r.Sequence).HasColumnName("sequence");
            row.Property(r => r.Number).HasColumnName("number").HasMaxLength(64);
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(2097152);
            row.Property(r => r.Format).HasColumnName("format").HasMaxLength(8);
            row.Property(r => r.Original).HasColumnName("original");
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<PaymentActivity>(row =>
        {
            row.ToTable("payment_activity", t =>
            {
                t.HasCheckConstraint("ck_payment_event", "revision >= 1 AND length(content) > 2 AND " +
                    "request_digest ~ '^[0-9A-F]{64}$' AND kind IN ('terms','schedule','hold','release','simulate'," +
                    "'intent','pending','declined','receipt','remind') AND " +
                    "((kind = 'receipt') = (reference IS NOT NULL)) AND " +
                    "((kind IN ('pending','declined') OR (kind = 'receipt' AND channel <> 'bank')) = (intent_id IS NOT NULL)) AND " +
                    "((request_id IS NULL) = (intent_id IS NOT NULL)) AND " +
                    "((kind IN ('intent','pending','declined','receipt')) = (channel IS NOT NULL)) AND " +
                    "(channel IS NULL OR channel IN ('bank','online','till')) AND (channel <> 'bank' OR kind = 'receipt')");
            });
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId, r.Revision }).HasName("pk_payment_activity");
            row.HasAlternateKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId, r.Id }).HasName("uk_payment_event");
            row.HasOne<IssuedInvoice>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_payment_invoice");
            row.HasOne<PaymentActivity>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId, r.IntentId })
                .HasPrincipalKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId, r.Id })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_payment_intent");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.RequestId }).HasFilter("request_id IS NOT NULL")
                .IsUnique().HasDatabaseName("ux_payment_command");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Channel, r.Reference }).HasFilter("reference IS NOT NULL")
                .IsUnique().HasDatabaseName("ux_payment_receipt");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.InvoiceId, r.IntentId })
                .HasFilter("intent_id IS NOT NULL AND kind IN ('declined','receipt')").IsUnique()
                .HasDatabaseName("ux_payment_result");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.InvoiceId).HasColumnName("invoice_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.Kind).HasColumnName("kind").HasMaxLength(16);
            row.Property(r => r.Channel).HasColumnName("channel").HasMaxLength(12);
            row.Property(r => r.Reference).HasColumnName("reference").HasMaxLength(80);
            row.Property(r => r.IntentId).HasColumnName("intent_id");
            row.Property(r => r.RequestDigest).HasColumnName("request_digest").HasMaxLength(64);
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(65536);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<PaymentEntry>(row =>
        {
            row.ToTable("payment_entry", t => t.HasCheckConstraint("ck_billing_payment",
                "amount > 0 AND amount <> 'NaN'::numeric AND length(reference) BETWEEN 1 AND 80 " +
                "AND digest ~ '^[0-9A-F]{64}$' AND paid_on BETWEEN DATE '2000-01-01' AND DATE '2199-12-31'"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id }).HasName("pk_billing_payment");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Reference }).IsUnique().HasDatabaseName("ux_billing_payment_ref");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.RequestId }).IsUnique().HasDatabaseName("ux_billing_payment_request");
            row.HasOne<IssuedInvoice>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_billing_payment");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.InvoiceId).HasColumnName("invoice_id");
            row.Property(r => r.RequestId).HasColumnName("request_id");
            row.Property(r => r.Reference).HasColumnName("reference").HasMaxLength(80);
            row.Property(r => r.PaidOn).HasColumnName("paid_on");
            row.Property(r => r.Amount).HasColumnName("amount").HasPrecision(19, 2);
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<DispatchAttempt>(row =>
        {
            row.ToTable("dispatch_attempt", t => t.HasCheckConstraint("ck_billing_dispatch", "attempt >= 1 AND " +
                "status IN ('received','unavailable','route_changed','receipt_pending')"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId, r.Attempt }).HasName("pk_billing_dispatch");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.InvoiceId }).HasFilter("status = 'received'")
                .IsUnique().HasDatabaseName("ux_billing_confirmation");
            row.HasOne<IssuedInvoice>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_billing_dispatch");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.InvoiceId).HasColumnName("invoice_id");
            row.Property(r => r.Attempt).HasColumnName("attempt");
            row.Property(r => r.Status).HasColumnName("status").HasMaxLength(32);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<ElectronicCopy>(row =>
        {
            row.ToTable("electronic_copy", t => t.HasCheckConstraint("ck_billing_copy",
                "profile = 'zugferd-2.5.2-en16931' AND digest ~ '^[0-9A-F]{64}$' AND xml_digest ~ '^[0-9A-F]{64}$' " +
                "AND octet_length(original) BETWEEN 8 AND 3000000"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId }).HasName("pk_billing_copy");
            row.HasOne<IssuedInvoice>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_billing_copy");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.InvoiceId).HasColumnName("invoice_id");
            row.Property(r => r.Number).HasColumnName("number").HasMaxLength(80);
            row.Property(r => r.Profile).HasColumnName("profile").HasMaxLength(40);
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(r => r.XmlDigest).HasColumnName("xml_digest").HasMaxLength(64);
            row.Property(r => r.Original).HasColumnName("original");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<IncomingInvoice>(row =>
        {
            row.ToTable("incoming_invoice", t =>
            {
                t.HasCheckConstraint("ck_billing_incoming_file", "digest ~ '^[0-9A-F]{64}$' AND " +
                    "length(content) > 2 AND (xml_digest IS NULL OR xml_digest ~ '^[0-9A-F]{64}$') AND " +
                    "((format = 'ubl' AND octet_length(original) BETWEEN 8 AND 524288) OR " +
                    "(format = 'zugferd' AND octet_length(original) BETWEEN 8 AND 4194304))");
                t.HasCheckConstraint("ck_billing_incoming_status", "(status = 'checked' AND reason = 'complete' " +
                    "AND business_key IS NOT NULL AND business_key ~ '^[0-9A-F]{64}$' AND number IS NOT NULL " +
                    "AND seller IS NOT NULL AND payable IS NOT NULL AND xml_digest IS NOT NULL) OR " +
                    "(status = 'rejected' AND reason <> 'complete' AND business_key IS NULL AND number IS NULL " +
                    "AND seller IS NULL AND payable IS NULL)");
            });
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id }).HasName("pk_billing_incoming");
            row.HasAlternateKey(r => new { r.TenantId, r.CompanyId, r.Id, r.Status, r.Digest })
                .HasName("ak_billing_incoming_status");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.Digest }).IsUnique().HasDatabaseName("ux_billing_file");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.BusinessKey }).IsUnique().HasDatabaseName("ux_billing_supplier_number");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Format).HasColumnName("format").HasMaxLength(16);
            row.Property(r => r.Status).HasColumnName("status").HasMaxLength(16);
            row.Property(r => r.Reason).HasColumnName("reason").HasMaxLength(40);
            row.Property(r => r.BusinessKey).HasColumnName("business_key").HasMaxLength(64);
            row.Property(r => r.Number).HasColumnName("number").HasMaxLength(80);
            row.Property(r => r.Seller).HasColumnName("seller").HasMaxLength(200);
            row.Property(r => r.Payable).HasColumnName("payable").HasMaxLength(24);
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(r => r.XmlDigest).HasColumnName("xml_digest").HasMaxLength(64);
            row.Property(r => r.Original).HasColumnName("original");
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(4194304);
            row.Property(r => r.Rules).HasColumnName("rules").HasMaxLength(40);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<PurchaseHandoff>(row =>
        {
            row.ToTable("purchase_handoff", t => t.HasCheckConstraint("ck_billing_handoff",
                "status = 'checked' AND length(content) > 2"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id }).HasName("pk_billing_handoff");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.IncomingId }).IsUnique().HasDatabaseName("ux_billing_transfer");
            row.HasOne<IncomingInvoice>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.CompanyId, r.IncomingId, r.Status, r.Digest })
                .HasPrincipalKey(r => new { r.TenantId, r.CompanyId, r.Id, r.Status, r.Digest })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_billing_transfer");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.IncomingId).HasColumnName("incoming_id");
            row.Property(r => r.Status).HasColumnName("status").HasMaxLength(16);
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(r => r.Content).HasColumnName("content").HasMaxLength(8192);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<TestEnvelope>(row =>
        {
            row.ToTable("test_envelope", t => t.HasCheckConstraint("ck_test_envelope", "digest ~ '^[0-9A-F]{64}$' " +
                "AND octet_length(original) BETWEEN 1 AND 8388608 AND channel IN ('test-pdf','test-ubl','test-bund')"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId }).HasName("pk_test_envelope");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.ReceiptId }).IsUnique().HasDatabaseName("ux_billing_receipt");
            row.HasOne<IssuedInvoice>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.InvoiceId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_test_envelope");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.InvoiceId).HasColumnName("invoice_id");
            row.Property(r => r.ReceiptId).HasColumnName("receipt_id");
            row.Property(r => r.Channel).HasColumnName("channel").HasMaxLength(24);
            row.Property(r => r.Destination).HasColumnName("destination").HasMaxLength(254);
            row.Property(r => r.Digest).HasColumnName("digest").HasMaxLength(64);
            row.Property(r => r.Original).HasColumnName("original");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
    }
}

public sealed class BillingDesignTimeFactory : IDesignTimeDbContextFactory<BillingDbContext>
{
    public BillingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<BillingDbContext>();
        BillingDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new BillingDbContext(options.Options);
    }
}
