using System.Globalization;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

// Fixture-only internal projection, not an authorization or read adapter. A
// ProjectFile does not contain a tenant or prove the origin of its disclosure.
// A later caller must supply the scoped file and the exact existing close
// journal header from the SAME authorized InFile callback. This code does not
// fetch either, establish that callback, or prove that supplied values are true.
internal static class NativeFeedbackClosureV1
{
    internal sealed record Binding(Guid TenantId, Guid CompanyId, Guid CustomerId, Guid ProjectId)
    {
        internal bool Complete => TenantId != Guid.Empty && CompanyId != Guid.Empty &&
            CustomerId != Guid.Empty && ProjectId != Guid.Empty;

        public override string ToString() => nameof(Binding);
    }

    // Only the minimal identity of the already-read immutable journal row, not
    // its actor, note, document or report. No header is inferred from the file.
    internal sealed record JournalHeader(Binding For, string? Kind, long Revision, DateTime OccurredAtUtc)
    {
        public override string ToString() => nameof(JournalHeader);
    }

    internal sealed record Descriptor(Binding For, long Revision, long DataRevision, DateTime OccurredAtUtc)
    {
        // The event identifier is only meaningful with the source scope, record
        // identifier and completion kind. It is not a bearer grant or a bus event.
        internal string RecordId => For.ProjectId.ToString("D");
        internal string EventId => "close/" + Revision.ToString(CultureInfo.InvariantCulture);

        public override string ToString() => nameof(Descriptor);
    }

    internal static Descriptor? FromBoundEvidence(Binding? expected, CustomerScope? scope,
        ProjectFile? file, JournalHeader? journal)
    {
        if (expected is not { Complete: true } || scope is null || file is null || journal is null ||
            journal.For != expected || scope.TenantId != expected.TenantId ||
            scope.ActorId == Guid.Empty || scope.MembershipId == Guid.Empty)
            return null;

        var rights = scope.Rights;
        if (rights is null || rights.Activity is not { ReadProjects: true, ReadProjectTime: true, ReadProjectCosts: true } ||
            rights.Properties is not { Read: true } || scope.Companies is not { } companies)
            return null;
        var seen = new HashSet<Guid>();
        foreach (var company in companies)
            if (company is null || company.Id == Guid.Empty || !seen.Add(company.Id))
                return null;
        if (!seen.Contains(expected.CompanyId))
            return null;

        if (file.Project is not { } project || project.Id != expected.ProjectId ||
            project.CustomerId != expected.CustomerId || project.CompanyId != expected.CompanyId ||
            file.Rights is not { Time: true, Costs: true, Properties: true } ||
            file.Partial || file.SiteId != null || !file.Closed || file.Closure is not { } closure)
            return null;

        // Inspection history can add later journal revisions after closure.
        // Never substitute the file's current revision for the immutable close.
        if (!StringComparer.Ordinal.Equals(journal.Kind, "close") ||
            closure.Revision <= 0 || closure.DataRevision != closure.Revision - 1 ||
            journal.Revision != closure.Revision || file.Revision < closure.Revision ||
            !ExactUtc(closure.OccurredAt) || !ExactUtc(journal.OccurredAtUtc) ||
            journal.OccurredAtUtc.Ticks != closure.OccurredAt.Ticks)
            return null;

        return new(expected, closure.Revision, closure.DataRevision, journal.OccurredAtUtc);
    }

    private static bool ExactUtc(DateTime at) =>
        at.Kind == DateTimeKind.Utc && at.Ticks != DateTime.MinValue.Ticks &&
        at.Ticks != DateTime.MaxValue.Ticks;
}
