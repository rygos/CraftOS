using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

internal sealed record ReceivedProjectPeriod(Guid TenantId, Guid CompanyId, Guid BranchId, Guid PeriodId,
    Guid ReceiptId, DateTime ReceivedAt, Guid ActorId, Guid MembershipId, string Month, string Lines);

internal static class PeriodReceiptModel
{
    internal static void Configure(ModelBuilder builder)
    {
        InboxPosition.Configure(builder);
        builder.Entity<ReceivedProjectPeriod>(row =>
        {
            row.ToTable("period_receipt", t =>
            {
                t.HasCheckConstraint("ck_receipt_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN " +
                    "(branch_id, receipt_id, actor_id, membership_id)");
                t.HasCheckConstraint("ck_receipt_month", "month ~ '^[0-9]{4}-(0[1-9]|1[0-2])$'");
                t.HasCheckConstraint("ck_receipt_lines", "jsonb_typeof(lines) = 'array'");
            });
            row.HasKey(p => new { p.TenantId, p.CompanyId, p.PeriodId }).HasName("pk_period_receipt");
            row.HasOne<InboxPosition>().WithOne().HasForeignKey<ReceivedProjectPeriod>(p =>
                new { p.TenantId, p.CompanyId, p.PeriodId }).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_receipt_position");
            row.HasIndex(p => new { p.TenantId, p.CompanyId, p.ReceiptId }).IsUnique().HasDatabaseName("ux_receipt_id");
            row.Property(p => p.TenantId).HasColumnName("tenant_id");
            row.Property(p => p.CompanyId).HasColumnName("company_id");
            row.Property(p => p.BranchId).HasColumnName("branch_id");
            row.Property(p => p.PeriodId).HasColumnName("period_id").ValueGeneratedNever();
            row.Property(p => p.ReceiptId).HasColumnName("receipt_id");
            row.Property(p => p.ReceivedAt).HasColumnName("received_at");
            row.Property(p => p.ActorId).HasColumnName("actor_id");
            row.Property(p => p.MembershipId).HasColumnName("membership_id");
            row.Property(p => p.Month).HasColumnName("month").HasMaxLength(7);
            row.Property(p => p.Lines).HasColumnName("lines").HasColumnType("jsonb");
        });
    }
}
