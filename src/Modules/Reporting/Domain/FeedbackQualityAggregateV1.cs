// Source-only Reporting foundation. No persisted, authorized, or exportable metric is created here.
using System;
using System.Collections.Generic;

namespace CraftOS.Reporting.Domain;

internal static class FeedbackQualityAggregateV1
{
    internal const int Version = 1;
    internal const int MinimumContributors = 5;
    internal const int MinimumRatings = 5;
    internal const int MaximumRows = 10_000;
    internal static readonly TimeSpan MaximumWindow = TimeSpan.FromDays(366);

    internal enum Lane { CrmTenant = 1, PortalCompany = 2 }
    internal enum Coverage { Complete = 1, Unknown = 2 }
    internal enum Outcome { Denied = 0, Unavailable = 1, Suppressed = 2, Published = 3 }

    // These constructible records describe synthetic caller fixtures, not an authorization grant.
    internal sealed record Scope(Lane Lane, Guid TenantId, Guid? CompanyId)
    {
        public override string ToString() => nameof(Scope);
    }

    internal sealed record Request(int Version, Scope? Scope, DateTimeOffset StartUtc, DateTimeOffset EndUtc, Coverage Coverage)
    {
        public override string ToString() => nameof(Request);
    }

    internal sealed record Rating(int Version, Scope? Scope, Guid RatingId, Guid ContributorId,
        DateTimeOffset RecordedUtc, int Score)
    {
        public override string ToString() => nameof(Rating);
    }

    internal sealed record Result
    {
        private Result(Outcome outcome, int? count, decimal? mean) =>
            (Outcome, Count, Mean) = (outcome, count, mean);
        internal Outcome Outcome { get; }
        internal int? Count { get; }
        internal decimal? Mean { get; }
        internal static Result Denied { get; } = new(FeedbackQualityAggregateV1.Outcome.Denied, null, null);
        internal static Result Unavailable { get; } = new(FeedbackQualityAggregateV1.Outcome.Unavailable, null, null);
        internal static Result Suppressed { get; } = new(FeedbackQualityAggregateV1.Outcome.Suppressed, null, null);
        internal static Result Publish(int count, decimal mean) => new(FeedbackQualityAggregateV1.Outcome.Published, count, mean);
        public override string ToString() => nameof(Result);
    }

    // Validate the request against an independently supplied exact synthetic scope.
    // The caller must establish actual permission and complete coverage elsewhere.
    // No mixed lane or company inference; no partial valid subset on malformed input.
    internal static Result Aggregate(Scope? fixtureScope, Request? request, Rating?[]? rows)
    {
        if (!ValidScope(fixtureScope) || request is null || request.Version != Version
            || request.Scope != fixtureScope || request.StartUtc.Offset != TimeSpan.Zero
            || request.EndUtc.Offset != TimeSpan.Zero || request.EndUtc <= request.StartUtc
            || request.EndUtc - request.StartUtc > MaximumWindow
            || request.Coverage is not (Coverage.Complete or Coverage.Unknown)
            || rows is null || rows.Length > MaximumRows)
        {
            return Result.Denied;
        }

        // Snapshot the bounded array once. Immutable row records prevent subsequent
        // caller replacement from changing the validated input used for the calculation.
        var snapshot = (Rating?[])rows.Clone();
        var ratingIds = new HashSet<Guid>();
        foreach (var row in snapshot)
        {
            if (row is null || row.Version != Version || row.Scope != fixtureScope
                || row.RatingId == Guid.Empty || row.ContributorId == Guid.Empty
                || row.RecordedUtc.Offset != TimeSpan.Zero
                || row.RecordedUtc < request.StartUtc || row.RecordedUtc >= request.EndUtc
                || row.Score is < 1 or > 5 || !ratingIds.Add(row.RatingId))
            {
                return Result.Denied;
            }
        }

        if (request.Coverage == Coverage.Unknown)
        {
            return Result.Unavailable;
        }

        // Empty and below-threshold groups are deliberately indistinguishable.
        // This fixed synthetic threshold is not an anonymity or legal guarantee.
        var contributors = new HashSet<Guid>();
        decimal sum = 0;
        foreach (var row in snapshot)
        {
            // Every immutable row was checked in the complete validation pass.
            var valid = row!;
            contributors.Add(valid.ContributorId);
            sum += valid.Score;
        }

        if (snapshot.Length < MinimumRatings || contributors.Count < MinimumContributors)
        {
            return Result.Suppressed;
        }

        return Result.Publish(snapshot.Length, decimal.Round(sum / snapshot.Length, 2, MidpointRounding.ToEven));
    }

    private static bool ValidScope(Scope? scope) => scope is not null && scope.TenantId != Guid.Empty
        && (scope.Lane switch
        {
            Lane.CrmTenant => scope.CompanyId is null,
            Lane.PortalCompany => scope.CompanyId is Guid company && company != Guid.Empty,
            _ => false
        });

    // Before any real reporting surface: separately settle authority, verified coverage,
    // fixed windows, anti-differencing/complementary suppression, retention and deletion.
    // Never use this synthetic policy as an employee metric, export grant or privacy proof.
}
