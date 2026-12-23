using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.Payroll;

internal sealed record ReceivedPeriod(Guid TenantId, Guid CompanyId, Guid BranchId, Guid PeriodId, Guid ReceiptId,
    DateTime ReceivedAt, Guid ActorId, Guid MembershipId, string Month, Guid EmployeeId,
    long Work, long Travel, long Break, long Gaps);

public sealed class PayrollDbContext(DbContextOptions<PayrollDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "payroll"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "payroll"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("payroll");
        InboxPosition.Configure(builder);
        builder.Entity<ReceivedPeriod>(row =>
        {
            row.ToTable("period_receipt", t =>
            {
                t.HasCheckConstraint("ck_receipt_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN " +
                    "(branch_id, receipt_id, actor_id, membership_id, employee_id)");
                t.HasCheckConstraint("ck_receipt_month", "month ~ '^[0-9]{4}-(0[1-9]|1[0-2])$'");
                t.HasCheckConstraint("ck_receipt_ticks", "least(work, travel, break_ticks, gaps) >= 0 " +
                    "AND work + travel + break_ticks + gaps <= 26820000000000");
            });
            row.HasKey(p => new { p.TenantId, p.CompanyId, p.PeriodId }).HasName("pk_period_receipt");
            row.HasOne<InboxPosition>().WithOne().HasForeignKey<ReceivedPeriod>(p =>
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
            row.Property(p => p.EmployeeId).HasColumnName("employee_id");
            row.Property(p => p.Work).HasColumnName("work");
            row.Property(p => p.Travel).HasColumnName("travel");
            row.Property(p => p.Break).HasColumnName("break_ticks");
            row.Property(p => p.Gaps).HasColumnName("gaps");
        });
    }
}

internal sealed class PayrollDesignTimeFactory : IDesignTimeDbContextFactory<PayrollDbContext>
{
    public PayrollDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PayrollDbContext>();
        PayrollDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new(options.Options);
    }
}
