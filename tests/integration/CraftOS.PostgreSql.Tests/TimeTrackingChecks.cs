using CraftOS.TimeTracking;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static class TimeTrackingChecks
{
    // Explicit inventory, not merely a count: both the fresh upgrade and
    // idempotent subsequent migration must retain these exact journals.
    private static readonly string[] ExpectedMigrations =
    [
        "20261221212611_InitialTimeTracking", "20261222100712_OwnTimesheets",
        "20261222135325_OwnAllocations", "20261222152228_TimeCorrections",
        "20261222190159_MonthlyPeriods", "20261222195005_PeriodWithdrawal",
        "20261222210223_CorrectionWithdrawal", "20261223062837_WarningAcknowledgements",
        "20261223075139_PeriodHandoffs", "20261223114500_StampJournal",
        "20261223123740_MobileAttendanceReceipts", "20261223150156_PeriodTransferMetadataPins"
    ];

    public static async Task VerifyAsync(string connectionString, CancellationToken cancellation)
    {
        var options = TimeTrackingDbContext.Configure(connectionString);
        await using (var db = new TimeTrackingDbContext(options))
        {
            Assert.False(db.Database.HasPendingModelChanges());
            await OwnTimesheetChecks.MigrateAsync(db, cancellation);
            Assert.Equal(ExpectedMigrations, (await db.Database.GetAppliedMigrationsAsync(cancellation)).ToArray());
        }

        var key = new TimesheetKey(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var start = new DateTimeOffset(2027, 10, 31, 2, 30, 0, TimeSpan.FromHours(2));
        var end = new DateTimeOffset(2027, 10, 31, 2, 30, 0, TimeSpan.FromHours(1));
        TimeInterval[] intervals =
        [
            new(TimeKind.Work, start.AddMinutes(10), end.AddTicks(-1)),
            new(TimeKind.Travel, start, start.AddMinutes(10)),
            new(TimeKind.Break, end.AddTicks(-1), end)
        ];
        var shift = new RecordedShift(key, start, end, intervals);
        var midnight = new DateTimeOffset(2027, 1, 5, 0, 0, 0, TimeSpan.Zero);
        var overnight = new RecordedShift(key with { Id = Guid.NewGuid() }, midnight.AddMinutes(-10), midnight.AddTicks(1),
        [
            new(TimeKind.Work, midnight.AddMinutes(-10), midnight),
            new(TimeKind.Travel, midnight.ToOffset(TimeSpan.FromHours(2)), midnight.AddTicks(1))
        ]);
        await using (var db = new TimeTrackingDbContext(options))
        {
            await db.AppendAsync(shift, cancellation);
            await db.AppendAsync(overnight, cancellation);
        }

        await using (var db = new TimeTrackingDbContext(options))
        {
            await db.Database.MigrateAsync("20261223150156_PeriodTransferMetadataPins", cancellation);
            Assert.Equal(ExpectedMigrations, (await db.Database.GetAppliedMigrationsAsync(cancellation)).ToArray());
            Assert.Equal(new[] { "20261223191000_PeriodTransferVoteJournal", "20261223210500_PeriodTransferProofReferences" },
                (await db.Database.GetPendingMigrationsAsync(cancellation)).ToArray());

            // Reuse the sheet ID in independent scopes, each with different data.
            foreach (var other in new[] { key with { TenantId = Guid.NewGuid() }, key with { CompanyId = Guid.NewGuid() },
                         key with { EmployeeId = Guid.NewGuid() } })
            {
                Assert.Null(await db.ReadAsync(other, cancellation));
                await db.AppendAsync(new RecordedShift(other, start, end, [new(TimeKind.Work, start, end)]), cancellation);
                var separate = await db.ReadAsync(other, cancellation);
                Assert.NotNull(separate);
                var work = Assert.Single(separate.Intervals);
                Assert.Equal(start.UtcTicks, work.Start.UtcTicks);
                Assert.Equal(end.UtcTicks, work.End.UtcTicks);
                Assert.Equal(TimeSpan.FromHours(1), separate.Totals.Work);
            }
        }

        var aborted = key with { Id = Guid.NewGuid() };
        await using (var db = new TimeTrackingDbContext(options))
        {
            Assert.Throws<ArgumentException>(() => new RecordedShift(aborted, start, end,
                [intervals[0], new(TimeKind.Break, start, end)]));
            var duplicate = new RecordedShift(key, start, end, [new(TimeKind.Travel, start, end)]);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.AppendAsync(duplicate, cancellation));

            await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
            await db.AppendAsync(new RecordedShift(aborted, start, end, intervals), cancellation);
            Assert.NotNull(await db.ReadAsync(aborted, cancellation));
            await transaction.RollbackAsync(cancellation);
        }

        await using var reader = new TimeTrackingDbContext(options);
        Assert.Null(await reader.ReadAsync(aborted, cancellation));
        // Include the one historical record from the upgrade check.
        Assert.Equal(6, await reader.Set<Timesheet>().CountAsync(cancellation));
        Assert.Equal(9, await reader.Set<TimeEntry>().CountAsync(cancellation));
        var night = await reader.ReadAsync(overnight.Key, cancellation);
        Assert.NotNull(night);
        Assert.Equal(overnight.Intervals, night.Intervals);
        Assert.Equal(midnight.AddTicks(1).UtcTicks, night.End.UtcTicks);
        Assert.Equal(TimeSpan.FromMinutes(10), night.Totals.Work);
        Assert.Equal(TimeSpan.FromTicks(1), night.Totals.Travel);

        var saved = await reader.ReadAsync(key, cancellation);
        Assert.NotNull(saved);
        Assert.Equal(key, saved.Key);
        Assert.Equal(start.UtcTicks, saved.Start.UtcTicks);
        Assert.Equal(end.UtcTicks, saved.End.UtcTicks);
        Assert.Equal(intervals, saved.Intervals);
        Assert.Equal(TimeSpan.FromMinutes(50).Add(TimeSpan.FromTicks(-1)), saved.Totals.Work);
        Assert.Equal(TimeSpan.FromMinutes(10), saved.Totals.Travel);
        Assert.Equal(TimeSpan.FromTicks(1), saved.Totals.Break);

        await OwnTimesheetChecks.VerifyAsync(connectionString, cancellation);
        await PeriodChecks.VerifyAsync(connectionString, cancellation);
        await WorkWarningChecks.VerifyAsync(connectionString, cancellation);
        await PendingStampChecks.VerifyAsync(connectionString, cancellation);
        await MobileAttendanceBindingChecks.VerifyAsync(connectionString, cancellation);
    }
}
