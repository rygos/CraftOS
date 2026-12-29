namespace CraftOS.FieldService;

// Pure synthetic fixture comparison; neither input/reference supplies authority.
// No history lookup, current-read proof, signature, approval or export.
internal enum ReportRevisionComparisonStatus { Unavailable, Compared }

internal readonly record struct ReportReferenceChanges(int Added, int Removed, int Changed);

internal sealed record ReportRevisionChanges(
    bool WorkChanged, bool ResultChanged, bool OpenPointsChanged,
    int OpenPointsBefore, int OpenPointsAfter,
    ReportReferenceChanges Media, ReportReferenceChanges Checklists,
    bool PlanRevisionChanged, bool EmployeeRevisionChanged,
    bool AssignmentRevisionChanged, bool AllocationRevisionChanged);

internal sealed record ReportRevisionComparisonResult(
    ReportRevisionComparisonStatus Status, ReportRevisionChanges? Changes = null);

internal static class WorkReportRevisionComparison
{
    // Only compare explicitly supplied adjacent immutable prepared fixture
    // versions. The expected references are consistency pins, not proof of
    // access. A future historical read must independently establish authority.
    internal static ReportRevisionComparisonResult Compare(
        WorkReportVersion? before, ReportReference expectedBefore,
        WorkReportVersion? after, ReportReference expectedAfter)
    {
        if (before is null || after is null ||
            before.Reference != expectedBefore || after.Reference != expectedAfter ||
            !Valid(before) || !Valid(after) ||
            before.Reference.Id != after.Reference.Id ||
            before.Reference.Revision == long.MaxValue ||
            after.Reference.Revision != before.Reference.Revision + 1 ||
            after.PreviousDigest != before.Reference.Digest ||
            before.Reference.Digest == after.Reference.Digest ||
            !after.Assignment.Follows(before.Assignment))
            return new(ReportRevisionComparisonStatus.Unavailable);

        return new(ReportRevisionComparisonStatus.Compared, new(
            !string.Equals(before.Work, after.Work, StringComparison.Ordinal),
            !string.Equals(before.Result, after.Result, StringComparison.Ordinal),
            !before.OpenPoints.SequenceEqual(after.OpenPoints, StringComparer.Ordinal),
            before.OpenPoints.Length, after.OpenPoints.Length,
            CountChanges(before.Media, after.Media, p => p.DocumentId),
            CountChanges(before.Checklists, after.Checklists, p => p.Version.ListId),
            before.Assignment.Context.PlanRevision != after.Assignment.Context.PlanRevision,
            before.Assignment.EmployeeRevision != after.Assignment.EmployeeRevision,
            before.Assignment.AssignmentRevision != after.Assignment.AssignmentRevision,
            before.Assignment.AllocationRevision != after.Assignment.AllocationRevision));
    }

    // Structural bounds mirror the prepared report contract; this does not
    // validate evidence releases, recalculate a digest or confer current access.
    private static bool Valid(WorkReportVersion version) =>
        version.Reference.Id != Guid.Empty && version.Reference.Revision > 0 &&
        ReportDigest.Valid(version.Reference.Digest) &&
        (version.Reference.Revision == 1
            ? version.PreviousDigest is null
            : ReportDigest.Valid(version.PreviousDigest)) &&
        version.Assignment.Valid &&
        ReportDigest.Text(version.Work, 4096) && ReportDigest.Text(version.Result, 4096) &&
        !version.OpenPoints.IsDefault && version.OpenPoints.Length <= 32 &&
        version.OpenPoints.All(point => ReportDigest.Text(point, 512)) &&
        !version.Media.IsDefault && version.Media.Length <= 16 &&
        version.Media.All(pin => pin.DocumentId != Guid.Empty && pin.VersionId != Guid.Empty &&
            pin.Version > 0 && ReportDigest.Valid(pin.Digest)) &&
        version.Media.DistinctBy(pin => pin.DocumentId).Count() == version.Media.Length &&
        version.Media.DistinctBy(pin => pin.VersionId).Count() == version.Media.Length &&
        !version.Checklists.IsDefault && version.Checklists.Length <= 16 &&
        version.Checklists.All(pin => pin.Version.Context == version.Assignment.Context &&
            pin.Version.ListId != Guid.Empty && pin.Version.Revision > 0 &&
            pin.Version.TemplateId != Guid.Empty && pin.Version.TemplateRevision > 0 &&
            Enum.IsDefined(pin.Version.Kind) && ReportDigest.Valid(pin.Digest)) &&
        version.Checklists.DistinctBy(pin => pin.Version.ListId).Count() == version.Checklists.Length;

    private static ReportReferenceChanges CountChanges<T>(
        IEnumerable<T> before, IEnumerable<T> after, Func<T, Guid> key)
    {
        var old = before.ToDictionary(key);
        var next = after.ToDictionary(key);
        return new(
            next.Keys.Count(id => !old.ContainsKey(id)),
            old.Keys.Count(id => !next.ContainsKey(id)),
            old.Count(pair => next.TryGetValue(pair.Key, out var value) &&
                !EqualityComparer<T>.Default.Equals(pair.Value, value)));
    }
}
