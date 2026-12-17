using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

internal sealed record DefectSource(Guid Id, Guid HandoverId, Guid PackageId, string Place, string Description);
internal sealed record InspectionEntry(Guid RequestId, string Digest, Handover? Handover = null,
    string? ProtectedProof = null, DefectSource? Opening = null, Guid? DefectId = null, DefectEvent? Event = null,
    Guid? MembershipId = null, WarrantyEntry? Warranty = null);

internal sealed class DefectHistory(DefectSource source)
{
    internal DefectSource Source => source;
    internal List<DefectEvent> Events { get; } = [];
    internal Guid MembershipId { get; set; }
    internal DefectEvent Last => Events[^1];
    internal string Status => Last.Action switch
    {
        "confirmed" => "closed",
        "reported" => "reported",
        _ => "open"
    };
    internal bool Assigned(CustomerScope actor) =>
        actor.ActorId == Last.Responsible.UserId && actor.MembershipId == MembershipId;

    internal DefectCase View(CustomerScope scope, InspectionAccess rights) =>
        new(source.Id, source.HandoverId, source.PackageId, source.Place, source.Description,
            Events[0].Date, Status, Last.Responsible, Last.Due,
            Events.Select(e => rights.Photos ? e : e with { Photo = null }).ToArray(),
            rights.Report && Status == "open" && Assigned(scope),
            rights.Verify && Status == "reported" && scope.ActorId != Last.ActorId);
}

internal sealed class InspectionHistory
{
    internal Dictionary<Guid, Handover> Handovers { get; } = [];
    internal Dictionary<Guid, string> Proofs { get; } = [];
    internal Dictionary<Guid, DefectHistory> Defects { get; } = [];
    internal List<WarrantyEntry> Warranties { get; } = [];
    private readonly Dictionary<(Guid Actor, Guid Request), string> requests = [];

    internal static bool IsInspection(string kind) =>
        kind is "handover" or "defect" or "reassign" or "repair" or "verify_repair" or "warranty";

    internal bool Replayed(Guid actor, Guid request, string digest)
    {
        if (!requests.TryGetValue((actor, request), out var prior)) return false;
        if (prior != digest) throw new CustomerException(CustomerError.Conflict);
        return true;
    }

    internal void Apply(ProjectRevision row)
    {
        var entry = JsonSerializer.Deserialize<InspectionEntry>(row.Content)
            ?? throw new CustomerException(CustomerError.Unavailable);
        requests.Add((row.ActorId, entry.RequestId), entry.Digest);
        if (entry.Handover is { } handover && entry.ProtectedProof is { } proof)
        {
            Handovers.Add(handover.Id, handover);
            Proofs.Add(handover.Id, proof);
        }
        if (entry.Warranty != null) Warranties.Add(entry.Warranty);
        if (entry.Opening is { } source) Defects.Add(source.Id, new(source));
        if (entry.Event is { } action && entry.DefectId is Guid id)
        {
            var history = Defects[id];
            if (entry.MembershipId is Guid membership) history.MembershipId = membership;
            history.Events.Add(action);
        }
    }

    internal AcceptedPart? First(Guid packageId) =>
        Handovers.Values.SelectMany(n => n.Parts).FirstOrDefault(p => p.PackageId == packageId);

    internal static InspectionAccess Access(CustomerScope scope, bool filtered)
    {
        var rights = scope.Rights.Activity;
        var writable = rights.ReadInspections && !filtered;
        return new(writable && rights.RecordInspections, rights.ReadInspectionProof,
            writable && rights.ManageDefects && rights.ReadProjectPhotos, writable && rights.ReportRepairs,
            writable && rights.VerifyRepairs, writable && rights.ManageWarranty, rights.ReadProjectPhotos);
    }

    internal InspectionLog? View(CustomerScope scope, HashSet<Guid> packages, bool filtered, DateOnly today)
    {
        if (!scope.Rights.Activity.ReadInspections) return null;
        var rights = Access(scope, filtered);
        var visible = Handovers.Values.Where(n => n.Parts.All(p => packages.Contains(p.PackageId))).ToArray();
        var ids = visible.Select(n => n.Id).ToHashSet();
        return new(rights, visible, Defects.Values.Where(d => ids.Contains(d.Source.HandoverId))
            .Select(d => d.View(scope, rights)).ToArray(), Warranties.Where(w => ids.Contains(w.HandoverId)).ToArray(),
            today);
    }
}
