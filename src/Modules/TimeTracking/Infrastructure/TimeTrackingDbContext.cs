using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.TimeTracking;

internal sealed record Timesheet(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid Id,
    long StartUtcTicks, long EndUtcTicks)
{
    // Rows recorded before the self-service contract had no client request ID.
    public Guid? RequestId { get; init; }
    public List<TimeEntry> Entries { get; } = [];
}

internal sealed record TimeEntry(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid TimesheetId,
    int Position, TimeKind Kind, long StartUtcTicks, long EndUtcTicks);

public sealed partial class TimeTrackingDbContext(DbContextOptions<TimeTrackingDbContext> options) : DbContext(options)
{
    private const string Schema = "time_tracking";
    private const string Bounds = "0 <= start_utc_ticks AND start_utc_ticks < end_utc_ticks AND end_utc_ticks <= 3155378975999999999";

    internal static DbContextOptions<TimeTrackingDbContext> Configure(string connectionString) =>
        new DbContextOptionsBuilder<TimeTrackingDbContext>()
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", Schema)).Options;

    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", Schema));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", Schema));

    internal async Task AppendAsync(RecordedShift shift, CancellationToken cancellation, Guid? requestId = null)
    {
        cancellation.ThrowIfCancellationRequested();
        var (tenant, company, employee, id) = shift.Key;
        var sheet = new Timesheet(tenant, company, employee, id, shift.Start.UtcTicks, shift.End.UtcTicks)
            { RequestId = requestId };
        sheet.Entries.AddRange(shift.Intervals.Select((interval, position) =>
            new TimeEntry(tenant, company, employee, id, position, interval.Kind, interval.Start.UtcTicks, interval.End.UtcTicks)));
        // One batch inside the caller's transaction (or SaveChanges' own transaction).
        // Never retry a failed batch implicitly on a later append.
        try
        {
            Add(sheet);
            await SaveChangesAsync(cancellation);
        }
        finally
        {
            ChangeTracker.Clear();
        }
    }

    internal async Task<RecordedShift?> ReadAsync(TimesheetKey key, CancellationToken cancellation)
    {
        key.Validate();
        var sheet = await Set<Timesheet>().AsNoTracking().Include(s => s.Entries)
            .SingleOrDefaultAsync(s => s.TenantId == key.TenantId && s.CompanyId == key.CompanyId
                && s.EmployeeId == key.EmployeeId && s.Id == key.Id, cancellation);
        if (sheet is null)
            return null;

        return new RecordedShift(key, Utc(sheet.StartUtcTicks), Utc(sheet.EndUtcTicks),
            sheet.Entries.OrderBy(e => e.Position).Select(e => new TimeInterval(e.Kind, Utc(e.StartUtcTicks), Utc(e.EndUtcTicks))));
    }

    // PostgreSQL timestamps have microsecond precision. Preserve every 100 ns domain tick.
    private static DateTimeOffset Utc(long ticks) => new(ticks, TimeSpan.Zero);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        ConfigureAllocations(builder);
        ConfigureCorrections(builder);
        ConfigurePeriods(builder);
        PeriodDeliveryModel.Configure(builder);
        PeriodTransferMetadataModel.Configure(builder);
        ConfigureWarnings(builder);
        builder.Entity<Timesheet>(row =>
        {
            row.ToTable("timesheet", t =>
            {
                t.HasCheckConstraint("ck_timesheet_bounds", Bounds);
                t.HasCheckConstraint("ck_timesheet_request", "request_id <> '00000000-0000-0000-0000-000000000000'");
                t.HasCheckConstraint("ck_timesheet_key",
                    "tenant_id <> '00000000-0000-0000-0000-000000000000' AND company_id <> '00000000-0000-0000-0000-000000000000' AND " +
                    "employee_id <> '00000000-0000-0000-0000-000000000000' AND id <> '00000000-0000-0000-0000-000000000000'");
            });
            row.HasKey(s => new { s.TenantId, s.CompanyId, s.EmployeeId, s.Id }).HasName("pk_timesheet");
            row.HasIndex(s => new { s.TenantId, s.CompanyId, s.EmployeeId, s.RequestId })
                .IsUnique().HasFilter("request_id IS NOT NULL").HasDatabaseName("ux_timesheet_request");
            row.HasIndex(s => new { s.TenantId, s.CompanyId, s.EmployeeId, s.StartUtcTicks, s.Id })
                .HasDatabaseName("ix_timesheet_start");
            row.Property(s => s.TenantId).HasColumnName("tenant_id");
            row.Property(s => s.CompanyId).HasColumnName("company_id");
            row.Property(s => s.EmployeeId).HasColumnName("employee_id");
            row.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
            row.Property(s => s.RequestId).HasColumnName("request_id");
            row.Property(s => s.StartUtcTicks).HasColumnName("start_utc_ticks");
            row.Property(s => s.EndUtcTicks).HasColumnName("end_utc_ticks");
        });
        MobileAttendanceModel.Configure(builder);
        builder.Entity<TimeEntry>(row =>
        {
            row.ToTable("time_entry", t =>
            {
                t.HasCheckConstraint("ck_time_entry_bounds", Bounds);
                t.HasCheckConstraint("ck_time_entry_position", "position >= 0");
                t.HasCheckConstraint("ck_time_entry_kind", "kind IN ('Work', 'Travel', 'Break')");
            });
            row.HasKey(e => new { e.TenantId, e.CompanyId, e.EmployeeId, e.TimesheetId, e.Position }).HasName("pk_time_entry");
            row.HasOne<Timesheet>().WithMany(s => s.Entries)
                .HasForeignKey(e => new { e.TenantId, e.CompanyId, e.EmployeeId, e.TimesheetId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_time_entry_timesheet");
            row.Property(e => e.TenantId).HasColumnName("tenant_id");
            row.Property(e => e.CompanyId).HasColumnName("company_id");
            row.Property(e => e.EmployeeId).HasColumnName("employee_id");
            row.Property(e => e.TimesheetId).HasColumnName("timesheet_id");
            row.Property(e => e.Position).HasColumnName("position");
            row.Property(e => e.Kind).HasColumnName("kind").HasConversion<string>();
            row.Property(e => e.StartUtcTicks).HasColumnName("start_utc_ticks");
            row.Property(e => e.EndUtcTicks).HasColumnName("end_utc_ticks");
        });
    }
}

internal sealed class TimeTrackingDesignTimeFactory : IDesignTimeDbContextFactory<TimeTrackingDbContext>
{
    public TimeTrackingDbContext CreateDbContext(string[] args) => new(TimeTrackingDbContext.Configure(string.Empty));
}
