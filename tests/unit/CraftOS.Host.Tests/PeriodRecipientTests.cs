using System.Text.Json;
using CraftOS.Context;
using CraftOS.Payroll;
using CraftOS.Payroll.Contracts.V1;
using CraftOS.Postgres;
using CraftOS.Projects;
using CraftOS.Projects.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PeriodRecipientTests
{
    private readonly Guid id = Guid.NewGuid(), employee = Guid.NewGuid(), project = Guid.NewGuid();
    private PayrollPeriod Pay => new(id, id, "2025-01", 1, null, employee, 1, 0, 0, 0);
    private ProjectPeriodLine Line => new(Guid.NewGuid(), project, 1, Guid.NewGuid(), Guid.NewGuid(), true, 1);
    private ProjectPeriod Period(params ProjectPeriodLine[] lines) => new(id, id, "2025-01", 1, null, lines);

    [Fact]
    public void RecipientsHaveSeparateWhitelistsAndStableOpaqueSeriesBindings()
    {
        static string[] Names(object value) => JsonSerializer.SerializeToElement(value).EnumerateObject()
            .Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["Break", "EmployeeId", "Gaps", "Id", "Month", "PreviousId", "SeriesId", "Travel", "Version", "Work"],
            Names(Pay));
        Assert.Equal(["Id", "Lines", "Month", "PreviousId", "SeriesId", "Version"], Names(Period(Line)));
        Assert.Equal(["AllocationId", "Billable", "OrderId", "ProjectId", "ProjectRevision", "TaskId", "Ticks"], Names(Line));
        Assert.DoesNotContain(employee.ToString(), JsonSerializer.Serialize(Period(Line)), StringComparison.OrdinalIgnoreCase);
        var key = InboxPosition.Bind(id, $"{employee:N}/2025-01");
        Assert.Equal(64, key.Length);
        Assert.NotEqual(key, InboxPosition.Bind(id, $"{employee:N}/2025-02"));
        Assert.NotEqual(key, InboxPosition.Bind(Guid.NewGuid(), $"{employee:N}/2025-01"));
        Assert.NotEqual(key, InboxPosition.Bind(id, "2025-01"));
    }

    [Fact]
    public void ReceiversRejectInvalidLengthsReferencesAndDuplicateAllocations()
    {
        PayrollPeriods.Validate(Pay);
        foreach (var invalid in new[] { Pay with { EmployeeId = Guid.Empty }, Pay with { Month = "2025-13" },
            Pay with { Travel = -1 }, Pay with { Break = -1 }, Pay with { Gaps = -1 },
            Pay with { Work = long.MaxValue, Travel = long.MaxValue } })
            Assert.Throws<ModuleException>(() => PayrollPeriods.Validate(invalid));
        var one = Line;
        Assert.Throws<ModuleException>(() => ProjectPeriods.Validate(Period(one, one)));
        foreach (var invalid in new[] { one with { AllocationId = Guid.Empty }, one with { ProjectId = Guid.Empty },
            one with { ProjectRevision = 0 }, one with { TaskId = Guid.Empty }, one with { OrderId = Guid.Empty },
            one with { Ticks = 0 }, one with { Ticks = long.MaxValue } })
            Assert.Throws<ModuleException>(() => ProjectPeriods.Validate(Period(invalid)));
    }

    [Fact]
    public void ProjectionKeepsTheLastTickAndRoundsOnlyAfterAggregation()
    {
        var items = Enumerable.Range(0, 3).Select(_ => Line with { Ticks = TimeSpan.TicksPerSecond }).ToArray();
        var rows = ProjectPeriods.Validate(Period(items));
        static decimal Hours(long ticks) => decimal.Round(ticks / (decimal)TimeSpan.TicksPerHour, 6, MidpointRounding.ToEven);
        Assert.Equal(0.000833m, Hours(rows.Sum(r => r.Ticks)));
        Assert.Equal(0.000834m, rows.Sum(r => Hours(r.Ticks)));
        Assert.Equal(1, Assert.Single(ProjectPeriods.Validate(Period(Line))).Ticks);
        Assert.Empty(ProjectPeriods.Validate(new(Guid.NewGuid(), id, "2025-01", 3, id, [])));
    }
}
