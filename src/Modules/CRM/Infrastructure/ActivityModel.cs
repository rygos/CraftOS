using Microsoft.EntityFrameworkCore;

namespace CraftOS.CRM;

internal sealed record ConversationNote(Guid TenantId, Guid Id, Guid CustomerId, string Body,
    bool Private, Guid ActorId, DateTime OccurredAt);
internal sealed record PriceGroup(Guid TenantId, Guid Id, string Code, string Label);
internal sealed record GroupSelection(Guid TenantId, Guid Id, Guid CustomerId, Guid? GroupId, DateOnly Since);
internal sealed record CustomerRate(Guid TenantId, Guid Id, Guid? CustomerId, Guid? GroupId, string Code,
    string Currency, decimal Amount, int DiscountBps, DateOnly Since, DateOnly? Until);
internal sealed record Opportunity(Guid TenantId, Guid Id, Guid CustomerId, Guid OwnerMembershipId, string Title,
    string Stage, string? Qualification, DateOnly? FollowUp, long Revision);
internal sealed record CustomerRating(Guid TenantId, Guid Id, Guid CustomerId, int Score,
    string? Comment, Guid RequestId, Guid ActorId, DateTime OccurredAt);
internal sealed record CreditPermission(Guid TenantId, Guid Id, bool Enabled, string Provider, string Approval,
    string Basis, string Purpose, int RetentionDays, long Revision);

internal static class ActivityModel
{
    internal static void Configure(ModelBuilder builder)
    {
        builder.Entity<ConversationNote>(table =>
        {
            table.ToTable("conversation_note", t =>
            {
                t.HasCheckConstraint("ck_conversation_note_body", "length(btrim(body)) > 0");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_conversation_note");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.CustomerId).HasColumnName("customer_id");
            table.Property(c => c.Body).HasColumnName("body").HasMaxLength(1600);
            table.Property(c => c.Private).HasColumnName("private");
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<Customer>().WithMany().HasForeignKey(c => new { c.TenantId, c.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_conversation_note_customer");
            table.HasIndex(c => new { c.TenantId, c.CustomerId, c.OccurredAt, c.Id }).HasDatabaseName("ix_note_history");
        });
        builder.Entity<PriceGroup>(table =>
        {
            table.ToTable("price_group", t =>
            {
                t.HasCheckConstraint("ck_price_group_code", "code ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_price_group");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.Code).HasColumnName("code").HasMaxLength(32);
            table.Property(c => c.Label).HasColumnName("label").HasMaxLength(120);
            table.HasIndex(c => new { c.TenantId, c.Code }).IsUnique().HasDatabaseName("ux_group_code");
        });
        builder.Entity<GroupSelection>(table =>
        {
            table.ToTable("group_selection");
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_group_selection");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.CustomerId).HasColumnName("customer_id");
            table.Property(c => c.GroupId).HasColumnName("group_id");
            table.Property(c => c.Since).HasColumnName("since");
            table.HasOne<Customer>().WithMany().HasForeignKey(c => new { c.TenantId, c.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_group_selection_customer");
            table.HasOne<PriceGroup>().WithMany().HasForeignKey(c => new { c.TenantId, c.GroupId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_group_selection_group");
            table.HasIndex(c => new { c.TenantId, c.CustomerId, c.Since }).IsUnique().HasDatabaseName("ux_customer_group_date");
        });
        builder.Entity<CustomerRate>(table =>
        {
            table.ToTable("customer_rate", t =>
            {
                t.HasCheckConstraint("ck_customer_rate_target", "(customer_id IS NULL) <> (group_id IS NULL)");
                t.HasCheckConstraint("ck_customer_rate_price", "amount >= 0 AND discount_bps BETWEEN 0 AND 10000");
                t.HasCheckConstraint("ck_customer_rate_currency", "currency ~ '^[A-Z]{3}$'");
                t.HasCheckConstraint("ck_customer_rate_dates", "until IS NULL OR since < until");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_customer_rate");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.CustomerId).HasColumnName("customer_id");
            table.Property(c => c.GroupId).HasColumnName("group_id");
            table.Property(c => c.Code).HasColumnName("code").HasMaxLength(32);
            table.Property(c => c.Currency).HasColumnName("currency").HasMaxLength(3);
            table.Property(c => c.Amount).HasColumnName("amount").HasPrecision(18, 4);
            table.Property(c => c.DiscountBps).HasColumnName("discount_bps");
            table.Property(c => c.Since).HasColumnName("since");
            table.Property(c => c.Until).HasColumnName("until");
            table.HasOne<Customer>().WithMany().HasForeignKey(c => new { c.TenantId, c.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_customer_rate_customer");
            table.HasOne<PriceGroup>().WithMany().HasForeignKey(c => new { c.TenantId, c.GroupId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_customer_rate_group");
            table.HasIndex(c => new { c.TenantId, c.CustomerId, c.Code, c.Currency, c.Since })
                .IsUnique().HasFilter("customer_id IS NOT NULL").HasDatabaseName("ux_customer_rate_start");
            table.HasIndex(c => new { c.TenantId, c.GroupId, c.Code, c.Currency, c.Since })
                .IsUnique().HasFilter("group_id IS NOT NULL").HasDatabaseName("ux_group_rate_start");
        });
        builder.Entity<Opportunity>(table =>
        {
            table.ToTable("opportunity", t =>
            {
                t.HasCheckConstraint("ck_opportunity_stage", "stage IN ('new','qualified','proposal','won','lost')");
                t.HasCheckConstraint("ck_opportunity_revision", "revision > 0");
                t.HasCheckConstraint("ck_opportunity_follow_up", "(stage IN ('won','lost')) = (follow_up IS NULL)");
                t.HasCheckConstraint("ck_opportunity_qualified", "stage IN ('new','lost') OR qualification IS NOT NULL");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_opportunity");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.CustomerId).HasColumnName("customer_id");
            table.Property(c => c.OwnerMembershipId).HasColumnName("owner_membership_id");
            table.Property(c => c.Title).HasColumnName("title").HasMaxLength(160);
            table.Property(c => c.Stage).HasColumnName("stage").HasMaxLength(16);
            table.Property(c => c.Qualification).HasColumnName("qualification").HasMaxLength(500);
            table.Property(c => c.FollowUp).HasColumnName("follow_up");
            table.Property(c => c.Revision).HasColumnName("revision").IsConcurrencyToken();
            table.HasOne<Customer>().WithMany().HasForeignKey(c => new { c.TenantId, c.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_opportunity_customer");
            table.HasIndex(c => new { c.TenantId, c.OwnerMembershipId, c.FollowUp, c.Id }).HasDatabaseName("ix_own_due");
        });
        builder.Entity<CustomerRating>(table =>
        {
            table.ToTable("customer_rating", t =>
            {
                t.HasCheckConstraint("ck_customer_rating_scale", "score BETWEEN 1 AND 5");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_customer_rating");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.CustomerId).HasColumnName("customer_id");
            table.Property(c => c.Score).HasColumnName("score");
            table.Property(c => c.Comment).HasColumnName("comment").HasMaxLength(800);
            table.Property(c => c.RequestId).HasColumnName("request_id");
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.HasOne<Customer>().WithMany().HasForeignKey(c => new { c.TenantId, c.CustomerId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_customer_rating_customer");
            table.HasIndex(c => new { c.TenantId, c.ActorId, c.RequestId }).IsUnique().HasDatabaseName("ux_rating_request");
        });
        builder.Entity<CreditPermission>(table =>
        {
            table.ToTable("credit_permission", t =>
            {
                t.HasCheckConstraint("ck_credit_permission_review", "NOT enabled OR (provider = 'synthetic-v1' AND length(btrim(approval)) > 0 AND length(btrim(basis)) > 0 AND purpose = 'test' AND retention_days BETWEEN 1 AND 30)");
                t.HasCheckConstraint("ck_credit_permission_revision", "revision >= 1");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_credit_permission");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.Enabled).HasColumnName("enabled");
            table.Property(c => c.Provider).HasColumnName("provider").HasMaxLength(24);
            table.Property(c => c.Approval).HasColumnName("approval").HasMaxLength(72);
            table.Property(c => c.Basis).HasColumnName("basis").HasMaxLength(72);
            table.Property(c => c.Purpose).HasColumnName("purpose").HasMaxLength(32);
            table.Property(c => c.RetentionDays).HasColumnName("retention_days");
            table.Property(c => c.Revision).HasColumnName("revision").IsConcurrencyToken();
            table.HasIndex(c => c.TenantId).IsUnique().HasDatabaseName("ux_credit_permission");
        });
    }
}
