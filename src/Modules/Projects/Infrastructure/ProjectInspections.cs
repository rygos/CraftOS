using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public sealed partial class OrderRegister : IProjectInspections
{
    private sealed record InspectionContext(ProjectRecord Project, Guid? Site, ProjectFile? Replay);

    private static string InspectionKind(InspectionChange input)
    {
        (string Kind, object? Value)[] choices =
        [
            ("handover", input.Handover), ("defect", input.Defect), ("reassign", input.Reassign),
            ("repair", input.Repair), ("verify_repair", input.Review), ("warranty", input.Warranty)
        ];
        var selected = choices.Where(c => c.Value != null).ToArray();
        if (input.RequestId == Guid.Empty || input.Revision < 1 || selected.Length != 1) throw BadPlan();
        return selected[0].Kind;
    }

    private static void AuthorizeInspection(CustomerScope scope, WorkState state, string kind, bool withPhoto)
    {
        var access = InspectionHistory.Access(scope, state.Sites.Values.Any(site => !site.Visible(scope)));
        var allowed = kind switch
        {
            "handover" => access.Record,
            "defect" or "reassign" => access.Defects,
            "repair" => access.Report,
            "verify_repair" => access.Verify,
            "warranty" => access.Warranty,
            _ => false
        };
        if (!allowed || withPhoto && !access.Photos) throw Denied();
    }

    private static AcceptedPart? EvidenceTarget(InspectionHistory history, InspectionChange input)
    {
        if (input.Defect is { } defect)
        {
            if (defect.Photo == null) throw BadPlan();
            return Accepted(history, defect.HandoverId, defect.PackageId);
        }
        if (input.Repair is not { Photo: not null } repair) return null;
        var source = history.Defects.GetValueOrDefault(repair.DefectId)?.Source ?? throw Unknown();
        return Accepted(history, source.HandoverId, source.PackageId);
    }

    public async Task<ProjectFile> Record(Guid tenantId, Guid customerId, Guid projectId, InspectionChange input,
        IInspectionPhotos photos, CancellationToken ct)
    {
        var kind = InspectionKind(input);
        var digest = InspectionDigest(input);
        var requested = input.Defect?.Photo ?? input.Repair?.Photo;
        ProjectFile? Check(CustomerScope scope, ProjectRecord project, WorkState state)
        {
            AuthorizeInspection(scope, state, kind, requested != null);
            if (state.Inspections.Replayed(scope.ActorId, input.RequestId, digest))
                return DisplayFile(scope, project, state, null);
            if (input.Revision != state.Revision) throw Stale();
            return null;
        }

        // Resolve team membership and the scanned document through their own authorized contexts.
        var context = await InFile(tenantId, customerId, projectId, null, async (scope, project) =>
        {
            var state = await LoadFile(tenantId, project, ct);
            var prior = Check(scope, project, state);
            return new InspectionContext(project, prior == null ? EvidenceTarget(state.Inspections, input)?.SiteId : null,
                prior);
        }, ct);
        if (context.Replay != null) return context.Replay;
        var responsible = input.Defect?.ResponsibleId ?? input.Reassign?.ResponsibleId;
        var member = responsible == null ? null : (await sources.Team(tenantId, context.Project.CompanyId, ct))
            .SingleOrDefault(m => m.Person.UserId == responsible) ?? throw Unknown();
        var photo = requested == null ? null : await photos.Resolve(tenantId, customerId, projectId,
            context.Site ?? throw Unknown(), requested, ct);

        return await InFile(tenantId, customerId, projectId, kind, async (scope, project) =>
        {
            var state = await LoadFile(tenantId, project, ct);
            var prior = Check(scope, project, state);
            if (prior != null) return prior;
            if (context.Site != EvidenceTarget(state.Inspections, input)?.SiteId) throw Stale();
            var now = ContractNow();
            var entry = new InspectionEntry(input.RequestId, digest);
            if (input.Handover != null)
                entry = AcceptWork(tenantId, projectId, state, entry, input.Handover, scope.ActorId, now);
            else if (input.Warranty != null)
                entry = entry with { Warranty = Warranty(state.Inspections, input.Warranty, scope.ActorId, now) };
            else entry = HandleDefect(state.Inspections, entry, input, scope, member, photo, now);
            var content = JsonSerializer.Serialize(entry);
            if (content.Length > 8388608) throw BadPlan();
            var row = new ProjectRevision(tenantId, projectId, customerId, project.CompanyId, checked(state.Revision + 1),
                scope.ActorId, now, kind, content);
            db.Add(row);
            await db.SaveChangesAsync(ct);
            state.Apply(row);
            return DisplayFile(scope, project, state, null);
        }, ct);
    }

    public Task<HandoverProof> Proof(Guid tenantId, Guid customerId, Guid projectId, Guid handoverId,
        CancellationToken ct) => InFile(tenantId, customerId, projectId, null, async (scope, project) =>
    {
        if (!scope.Rights.Activity.ReadInspectionProof) throw Denied();
        var state = await LoadFile(tenantId, project, ct);
        var history = state.Inspections;
        if (!history.Handovers.TryGetValue(handoverId, out var protocol) ||
            protocol.Parts.Any(p => !state.Sites[p.SiteId].Visible(scope))) throw Unknown();
        var text = inspectionSeal.Unprotect(tenantId, project.Id, handoverId, history.Proofs[handoverId]);
        var proof = JsonSerializer.Deserialize<HandoverProof>(text);
        if (proof == null || proof.HandoverId != handoverId || proof.Digest != InspectionDigest(protocol))
            throw new CustomerException(CustomerError.Unavailable);
        return proof;
    }, ct);
}
