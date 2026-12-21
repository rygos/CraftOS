using CraftOS.HumanResources;
using Xunit;

namespace CraftOS.Host.Tests;

public class UnavailabilityProjectionTests
{
    private static readonly Guid Tenant = new("10000000-0000-4000-8000-000000000001");
    private static readonly Guid Company = new("20000000-0000-4000-8000-000000000001");
    private static readonly Guid First = new("30000000-0000-4000-8000-000000000001");
    private static readonly Guid Second = new("30000000-0000-4000-8000-000000000002");
    private static readonly DateTimeOffset Start = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(4);

    private static EffectiveUnavailability Slot(Guid person, int from, int to) =>
        new(Tenant, Company, person, Start.AddMinutes(from), Start.AddMinutes(to));

    [Fact]
    public void ClipsToEightUntilNoonAndMergesOverlapsAndAdjacentWindows()
    {
        var windows = UnavailabilityProjection.Project(Tenant, Company, [First], Start, End,
        [
            Slot(First, 180, 300), Slot(First, 120, 150),
            Slot(First, -60, 60), Slot(First, 30, 120)
        ]);

        Assert.Equal(new[]
        {
            new UnavailableWindow(First, Start, Start.AddMinutes(150)),
            new UnavailableWindow(First, Start.AddHours(3), End)
        }, windows);
    }

    [Fact]
    public void ScopeAndSelectionExcludeOtherWindowsEvenWithTheSameEmployeeId()
    {
        var other = Slot(First, 30, 50);
        var windows = UnavailabilityProjection.Project(Tenant, Company, [First], Start, End,
        [
            other with { TenantId = new("10000000-0000-4000-8000-000000000002") },
            other with { CompanyId = new("20000000-0000-4000-8000-000000000002") },
            Slot(Second, 0, 120), Slot(First, 10, 20)
        ]);

        Assert.Equal(new UnavailableWindow(First, Start.AddMinutes(10), Start.AddMinutes(20)), Assert.Single(windows));
    }

    [Fact]
    public void DuplicateAndNestedIntervalsPreserveTheOutermostEndAndOrderIsStable()
    {
        EffectiveUnavailability[] intervals =
        [
            Slot(Second, 30, 60), Slot(First, 150, 180), Slot(First, 0, 60),
            Slot(First, 10, 20), Slot(First, 0, 60), Slot(First, 50, 90)
        ];
        var expected = new[]
        {
            new UnavailableWindow(First, Start, Start.AddMinutes(90)),
            new UnavailableWindow(First, Start.AddMinutes(150), Start.AddMinutes(180)),
            new UnavailableWindow(Second, Start.AddMinutes(30), Start.AddMinutes(60))
        };

        Assert.Equal(expected, UnavailabilityProjection.Project(Tenant, Company, [Second, First], Start, End, intervals));
        Assert.Equal(expected, UnavailabilityProjection.Project(Tenant, Company, [First, First, Second], Start, End,
            intervals.Reverse()));
    }

    [Fact]
    public void ContactAtEitherBoundaryAndEmptySelectionsProduceNoWindows()
    {
        Assert.Empty(UnavailabilityProjection.Project(Tenant, Company, [First], Start, End,
            [Slot(First, -60, 0), Slot(First, 240, 300)]));
        Assert.Empty(UnavailabilityProjection.Project(Tenant, Company, [], Start, End, [Slot(First, 0, 60)]));
        Assert.Empty(UnavailabilityProjection.Project(Tenant, Company, [First], Start, End, []));
    }

    [Fact]
    public void DifferentOffsetsPreserveOneTickWindowsAndOneTickGapInUtc()
    {
        var local = Start.ToOffset(TimeSpan.FromHours(2));
        var windows = UnavailabilityProjection.Project(Tenant, Company, [First], local, local.AddTicks(3),
        [
            new(Tenant, Company, First, local.AddTicks(2), End),
            new(Tenant, Company, First, Start.AddMinutes(-1), local.AddTicks(1))
        ]);

        Assert.Equal(new[]
        {
            new UnavailableWindow(First, Start, Start.AddTicks(1)),
            new UnavailableWindow(First, Start.AddTicks(2), Start.AddTicks(3))
        }, windows);
        Assert.All(windows, window =>
        {
            Assert.Equal(TimeSpan.Zero, window.StartUtc.Offset);
            Assert.Equal(TimeSpan.Zero, window.EndUtc.Offset);
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void EmptyOrReversedBoundsAreRejected(int ticks)
    {
        var end = Start.AddTicks(ticks).ToOffset(TimeSpan.FromHours(1));
        Assert.Throws<ArgumentException>("end", () =>
            UnavailabilityProjection.Project(Tenant, Company, [First], Start, end, []));
        Assert.Throws<ArgumentException>("intervals", () =>
            UnavailabilityProjection.Project(Tenant, Company, [First], Start, End,
                [new(Tenant, Company, First, Start, end)]));
    }

    [Fact]
    public void QueryKeysAndCollectionsAreRequired()
    {
        Assert.Throws<ArgumentException>("tenantId", () =>
            UnavailabilityProjection.Project(Guid.Empty, Company, [First], Start, End, []));
        Assert.Throws<ArgumentException>("companyId", () =>
            UnavailabilityProjection.Project(Tenant, Guid.Empty, [First], Start, End, []));
        Assert.Throws<ArgumentException>("employeeIds", () =>
            UnavailabilityProjection.Project(Tenant, Company, [First, Guid.Empty], Start, End, []));
        Assert.Throws<ArgumentNullException>("employeeIds", () =>
            UnavailabilityProjection.Project(Tenant, Company, null!, Start, End, []));
        Assert.Throws<ArgumentNullException>("intervals", () =>
            UnavailabilityProjection.Project(Tenant, Company, [First], Start, End, null!));
    }

    [Fact]
    public void MissingIntervalKeysAreRejectedBeforeFiltering()
    {
        var slot = Slot(First, 0, 60);
        EffectiveUnavailability[] invalidSlots =
        [
            slot with { TenantId = Guid.Empty },
            slot with { CompanyId = Guid.Empty },
            slot with { EmployeeId = Guid.Empty }
        ];
        foreach (var invalid in invalidSlots)
            Assert.Throws<ArgumentException>("intervals", () =>
                UnavailabilityProjection.Project(Tenant, Company, [First], Start, End, [invalid]));
    }
}
