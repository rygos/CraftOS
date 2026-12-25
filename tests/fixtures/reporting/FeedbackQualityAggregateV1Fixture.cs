// Package-free synthetic executable fixture. No tracked project references this file.
using System;
using System.Linq;
using static CraftOS.Reporting.Domain.FeedbackQualityAggregateV1;

namespace CraftOS.Reporting.Fixtures;

internal static class FeedbackQualityAggregateV1Fixture
{
    private static Guid Id(int value) => new(value, 0, 0, new byte[8]);
    private static readonly Scope Crm = new(Lane.CrmTenant, Id(1), null);
    private static readonly Scope Portal = new(Lane.PortalCompany, Id(1), Id(2));
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddDays(1);

    private static Request Query(Scope scope, Coverage coverage = Coverage.Complete) =>
        new(CraftOS.Reporting.Domain.FeedbackQualityAggregateV1.Version, scope, Start, End, coverage);

    private static Rating?[] Rows(Scope scope, int count = 5) =>
        Enumerable.Range(1, count).Select(i => (Rating?)new Rating(CraftOS.Reporting.Domain.FeedbackQualityAggregateV1.Version, scope, Id(100_000 + i),
            Id(200_000 + i), Start.AddTicks(i), 3)).ToArray();

    private static void Check(bool success)
    {
        if (!success) throw new InvalidOperationException("Synthetic aggregate assertion failed.");
    }

    private static void Hidden(Result result, Outcome outcome) =>
        Check(result.Outcome == outcome && result.Count is null && result.Mean is null);

    private static void Published(Result result, int count, decimal mean) =>
        Check(result.Outcome == Outcome.Published && result.Count == count && result.Mean == mean);

    private static void CrmTenantOnly() => Published(Aggregate(Crm, Query(Crm), Rows(Crm)), 5, 3m);
    private static void PortalCompanyOnly() => Published(Aggregate(Portal, Query(Portal), Rows(Portal)), 5, 3m);

    private static void InvalidScopeShapes()
    {
        foreach (var scope in new[] { new Scope(Lane.CrmTenant, Id(1), Id(2)),
            new Scope(Lane.PortalCompany, Id(1), null), new Scope(Lane.PortalCompany, Id(1), Guid.Empty),
            new Scope(Lane.CrmTenant, Guid.Empty, null), new Scope((Lane)99, Id(1), null) })
            Hidden(Aggregate(scope, Query(scope), Rows(scope)), Outcome.Denied);
    }

    private static void ForeignRequestScope()
    {
        Hidden(Aggregate(Crm, Query(Portal), Rows(Portal)), Outcome.Denied);
        Hidden(Aggregate(Portal, Query(Crm), Rows(Crm)), Outcome.Denied);
        var other = Portal with { CompanyId = Id(3) };
        Hidden(Aggregate(Portal, Query(other), Rows(other)), Outcome.Denied);
    }

    private static void MixedLaneWholeBatchDenied()
    {
        var rows = Rows(Crm, 6);
        rows[^1] = rows[^1]! with { Scope = Portal };
        Hidden(Aggregate(Crm, Query(Crm), rows), Outcome.Denied);
        rows = Rows(Portal, 6);
        rows[^1] = rows[^1]! with { Scope = Crm };
        Hidden(Aggregate(Portal, Query(Portal), rows), Outcome.Denied);
    }

    private static void ForeignTenantWholeBatchDenied()
    {
        var rows = Rows(Crm, 6);
        rows[^1] = rows[^1]! with { Scope = Crm with { TenantId = Id(9) } };
        Hidden(Aggregate(Crm, Query(Crm), rows), Outcome.Denied);
    }

    private static void ForeignCompanyWholeBatchDenied()
    {
        var rows = Rows(Portal, 6);
        rows[^1] = rows[^1]! with { Scope = Portal with { CompanyId = Id(9) } };
        Hidden(Aggregate(Portal, Query(Portal), rows), Outcome.Denied);
    }

    private static void EmptyAndTinySameResult()
    {
        var empty = Aggregate(Crm, Query(Crm), Rows(Crm, 0));
        Hidden(empty, Outcome.Suppressed);
        for (var count = 1; count < MinimumRatings; count++)
        {
            var tiny = Aggregate(Crm, Query(Crm), Rows(Crm, count));
            Hidden(tiny, Outcome.Suppressed);
            Check(empty == tiny);
        }
    }

    private static void RepeatedContributorCannotReleaseTinyGroup()
    {
        var rows = Rows(Portal, 20);
        for (var i = 0; i < rows.Length; i++)
            rows[i] = rows[i]! with { ContributorId = Id(200_000 + i % 4) };
        Hidden(Aggregate(Portal, Query(Portal), rows), Outcome.Suppressed);
        rows[^1] = rows[^1]! with { ContributorId = Id(200_004) };
        Published(Aggregate(Portal, Query(Portal), rows), 20, 3m);
    }

    private static void UnknownCoverageNoCounts()
    {
        Hidden(Aggregate(Crm, Query(Crm, Coverage.Unknown), Rows(Crm)), Outcome.Unavailable);
        Hidden(Aggregate(Crm, Query(Crm, Coverage.Unknown), Rows(Crm, 0)), Outcome.Unavailable);
    }

    private static void UnknownStillValidatesAllRows()
    {
        var rows = Rows(Crm, 6);
        rows[^1] = rows[^1]! with { Score = 0 };
        Hidden(Aggregate(Crm, Query(Crm, Coverage.Unknown), rows), Outcome.Denied);
    }

    private static void DuplicateEvenExactReplayDenied()
    {
        var rows = Rows(Crm, 6);
        rows[^1] = rows[0];
        Hidden(Aggregate(Crm, Query(Crm), rows), Outcome.Denied);
        rows[^1] = rows[0]! with { Score = 5 };
        Hidden(Aggregate(Crm, Query(Crm), rows), Outcome.Denied);
    }

    private static void InvalidVersionsAndCoverage()
    {
        Hidden(Aggregate(Crm, Query(Crm) with { Version = 0 }, Rows(Crm)), Outcome.Denied);
        Hidden(Aggregate(Crm, Query(Crm) with { Coverage = (Coverage)99 }, Rows(Crm)), Outcome.Denied);
        var rows = Rows(Crm, 6);
        rows[^1] = rows[^1]! with { Version = 2 };
        Hidden(Aggregate(Crm, Query(Crm), rows), Outcome.Denied);
    }

    private static void NullInputsDenied()
    {
        Hidden(Aggregate(null, Query(Crm), Rows(Crm)), Outcome.Denied);
        Hidden(Aggregate(Crm, null, Rows(Crm)), Outcome.Denied);
        Hidden(Aggregate(Crm, Query(Crm) with { Scope = null }, Rows(Crm)), Outcome.Denied);
        Hidden(Aggregate(Crm, Query(Crm), null), Outcome.Denied);
        var rows = Rows(Crm, 6);
        rows[^1] = null;
        Hidden(Aggregate(Crm, Query(Crm), rows), Outcome.Denied);
        rows[^1] = rows[0]! with { Scope = null, RatingId = Id(777) };
        Hidden(Aggregate(Crm, Query(Crm), rows), Outcome.Denied);
    }

    private static void InvalidIdsAndScores()
    {
        var rows = Rows(Crm, 6);
        var last = rows[^1]!;
        foreach (var bad in new[] { last with { RatingId = Guid.Empty },
            last with { ContributorId = Guid.Empty }, last with { Score = 0 }, last with { Score = 6 } })
        {
            rows[^1] = bad;
            Hidden(Aggregate(Crm, Query(Crm), rows), Outcome.Denied);
        }
        rows[^1] = last with { Score = 1 };
        rows[0] = rows[0]! with { Score = 5 };
        Published(Aggregate(Crm, Query(Crm), rows), 6, 3m);
    }

    private static void HalfOpenUtcTickBoundaries()
    {
        var rows = Rows(Portal);
        rows[0] = rows[0]! with { RecordedUtc = Start };
        rows[^1] = rows[^1]! with { RecordedUtc = End.AddTicks(-1) };
        Published(Aggregate(Portal, Query(Portal), rows), 5, 3m);
        rows[^1] = rows[^1]! with { RecordedUtc = End };
        Hidden(Aggregate(Portal, Query(Portal), rows), Outcome.Denied);
        rows[^1] = rows[^1]! with { RecordedUtc = Start.AddTicks(-1) };
        Hidden(Aggregate(Portal, Query(Portal), rows), Outcome.Denied);
    }

    private static void NonUtcSameInstantDenied()
    {
        var offset = TimeSpan.FromHours(1);
        Hidden(Aggregate(Crm, Query(Crm) with { StartUtc = Start.ToOffset(offset) }, Rows(Crm)), Outcome.Denied);
        Hidden(Aggregate(Crm, Query(Crm) with { EndUtc = End.ToOffset(offset) }, Rows(Crm)), Outcome.Denied);
        var rows = Rows(Crm);
        rows[^1] = rows[^1]! with { RecordedUtc = Start.ToOffset(offset) };
        Hidden(Aggregate(Crm, Query(Crm), rows), Outcome.Denied);
    }

    private static void WindowBounds()
    {
        Hidden(Aggregate(Crm, Query(Crm) with { EndUtc = Start }, Rows(Crm)), Outcome.Denied);
        Hidden(Aggregate(Crm, Query(Crm) with { EndUtc = Start.AddTicks(-1) }, Rows(Crm)), Outcome.Denied);
        var endpoint = Start.Add(MaximumWindow);
        Published(Aggregate(Crm, Query(Crm) with { EndUtc = endpoint }, Rows(Crm)), 5, 3m);
        Hidden(Aggregate(Crm, Query(Crm) with { EndUtc = endpoint.AddTicks(1) }, Rows(Crm)), Outcome.Denied);
    }

    private static void RowBounds()
    {
        Published(Aggregate(Crm, Query(Crm), Rows(Crm, MaximumRows)), MaximumRows, 3m);
        Hidden(Aggregate(Crm, Query(Crm), Rows(Crm, MaximumRows + 1)), Outcome.Denied);
    }

    private static void ExactDecimalMidpointsToEven()
    {
        var rows = Rows(Crm, 40);
        for (var i = 0; i < rows.Length; i++) rows[i] = rows[i]! with { Score = 1 };
        rows[0] = rows[0]! with { Score = 2 };
        Published(Aggregate(Crm, Query(Crm), rows), 40, 1.02m);
        rows[0] = rows[0]! with { Score = 4 };
        Published(Aggregate(Crm, Query(Crm), rows), 40, 1.08m);
    }

    private static void OrdinalGuidIdentityAndOrderIndependence()
    {
        var rows = Rows(Crm, 6);
        rows[^1] = rows[^1]! with { Score = 4 };
        var first = Aggregate(Crm, Query(Crm), rows);
        Published(first, 6, 3.17m);
        Array.Reverse(rows);
        Check(first == Aggregate(Crm, Query(Crm), rows));
    }

    private static void RedactedDiagnostics()
    {
        Check(Crm.ToString() == "Scope" && Query(Crm).ToString() == "Request"
            && Rows(Crm)[0]!.ToString() == "Rating"
            && Aggregate(Crm, Query(Crm), Rows(Crm)).ToString() == "Result");
    }

    internal static int Main()
    {
        Action[] cases = [CrmTenantOnly, PortalCompanyOnly, InvalidScopeShapes, ForeignRequestScope,
            MixedLaneWholeBatchDenied, ForeignTenantWholeBatchDenied, ForeignCompanyWholeBatchDenied,
            EmptyAndTinySameResult, RepeatedContributorCannotReleaseTinyGroup, UnknownCoverageNoCounts,
            UnknownStillValidatesAllRows, DuplicateEvenExactReplayDenied, InvalidVersionsAndCoverage,
            NullInputsDenied, InvalidIdsAndScores, HalfOpenUtcTickBoundaries, NonUtcSameInstantDenied,
            WindowBounds, RowBounds, ExactDecimalMidpointsToEven, OrdinalGuidIdentityAndOrderIndependence,
            RedactedDiagnostics];
        foreach (var test in cases)
        {
            try { test(); }
            catch { Console.WriteLine("FAIL " + test.Method.Name); return 1; }
            Console.WriteLine("PASS " + test.Method.Name);
        }
        return 0;
    }
}
