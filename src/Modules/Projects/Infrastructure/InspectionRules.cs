using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public sealed partial class OrderRegister
{
    private static readonly TimeZoneInfo InspectionZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private static DateOnly InspectionDay(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, InspectionZone));

    private static string InspectionDigest<T>(T value) =>
        System.Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    internal static void CheckSignatory(HandoverInput input)
    {
        var name = Label(input.SignedName, 100);
        if (!input.Confirmed || !name.Any(char.IsLetter) || name.Any(c => char.GetUnicodeCategory(c) is
            UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)) throw BadPlan();
        if (input.Ink == null) return;
        if (input.Ink.Length is 0 or > 32) throw BadPlan();
        var count = 0;
        foreach (var stroke in input.Ink)
            if (stroke is not { Length: >= 2 } || (count += stroke.Length) > 1600 ||
                stroke.Any(p => p == null || p.X is < 0 or > 640 || p.Y is < 0 or > 200) ||
                stroke.All(p => p == stroke[0])) throw BadPlan();
    }

    private InspectionEntry AcceptWork(Guid tenant, Guid project, WorkState state, InspectionEntry entry,
        HandoverInput input, Guid actor, DateTime now)
    {
        CheckSignatory(input);
        if (input.Kind is not ("partial" or "final") || input.Date.Year < 1900 || input.Date > InspectionDay(now) ||
            input.PackageIds is not { Length: >= 1 and <= 500 } packages ||
            packages.Distinct().Count() != packages.Length) throw BadPlan();
        var history = state.Inspections;
        if (input.Kind == "final" && (packages.Length != state.Packages.Count ||
            history.Handovers.Values.Any(h => h.Kind == "final" || h.Date > input.Date))) throw Stale();
        var id = Guid.CreateVersion7();
        var parts = packages.Select(key =>
        {
            if (!state.Packages.TryGetValue(key, out var package)) throw Unknown();
            if (!package.Done || state.Tasks.Values.Any(t => t.PackageId == key && !t.Done)) throw Stale();
            if (history.First(key) is { } taken)
            {
                if (input.Kind != "final") throw Stale();
                return taken;
            }
            return new AcceptedPart(key, package.Title, package.Trade, package.SiteId, state.Sites[package.SiteId].Name,
                id, input.Date);
        }).ToArray();
        var protocol = new Handover(id, input.Kind, input.Date, Label(input.Scope, 800),
            string.IsNullOrWhiteSpace(input.Reservations) ? null : Label(input.Reservations, 800), parts, actor, now);
        var proof = new HandoverProof(id, input.SignedName!.Trim(), input.Ink, InspectionDigest(protocol));
        return entry with { Handover = protocol, ProtectedProof = inspectionSeal.Protect(tenant, project, id,
            JsonSerializer.Serialize(proof)) };
    }

    private static AcceptedPart Accepted(InspectionHistory history, Guid handover, Guid package)
    {
        var protocol = history.Handovers.GetValueOrDefault(handover) ?? throw Unknown();
        return protocol.Parts.SingleOrDefault(p => p.PackageId == package) ?? throw Unknown();
    }

    internal static WarrantyEntry Warranty(InspectionHistory history, WarrantyInput input, Guid actor, DateTime now)
    {
        var part = Accepted(history, input.HandoverId, input.PackageId);
        if (part.OriginalId != input.HandoverId) throw Stale();
        var reference = Label(input.Reference, 240);
        var reason = Label(input.Reason, 400);
        var prior = history.Warranties.LastOrDefault(w => w.PackageId == input.PackageId);
        if (input.Basis == "review")
        {
            if (prior is null or { Basis: "review" } || input.Start != null || input.End != null) throw BadPlan();
        }
        else
        {
            if (input.Basis is not ("acceptance" or "agreement") || input.Start is not { } start ||
                input.End is not { } end || start.Year < 1900 || end <= start ||
                input.Basis == "acceptance" && start != part.OriginalDate) throw BadPlan();
            if (prior != null && prior.Basis == input.Basis && prior.Reference == reference &&
                prior.Start == start && prior.End == end) throw Stale();
        }
        return new(input.HandoverId, input.PackageId, input.Basis, reference, input.Start, input.End, reason, actor, now);
    }

    private static InspectionEntry HandleDefect(InspectionHistory history, InspectionEntry entry, InspectionChange input,
        CustomerScope scope, ProjectMember? person, InspectionImage? photo, DateTime now)
    {
        var day = InspectionDay(now);
        var user = scope.ActorId;
        if (input.Defect is { } defect)
        {
            var protocol = history.Handovers.GetValueOrDefault(defect.HandoverId) ?? throw Unknown();
            Accepted(history, defect.HandoverId, defect.PackageId);
            if (defect.Found < protocol.Date || defect.Found > day || defect.Due < defect.Found ||
                photo == null || person == null) throw BadPlan();
            var source = new DefectSource(Guid.CreateVersion7(), protocol.Id, defect.PackageId,
                Label(defect.Place, 180), Label(defect.Description, 800));
            return entry with
            {
                Opening = source, DefectId = source.Id, MembershipId = person.MembershipId,
                Event = new("opened", defect.Found, source.Description, person.Person, defect.Due, user, now, photo, true)
            };
        }
        var id = input.Reassign?.DefectId ?? input.Repair?.DefectId ?? input.Review?.DefectId ?? throw BadPlan();
        var problem = history.Defects.GetValueOrDefault(id) ?? throw Unknown();
        var last = problem.Last;
        var item = entry with { DefectId = id };
        if (input.Reassign is { } plan)
        {
            if (problem.Status != "open" || last.Responsible.UserId == plan.ResponsibleId &&
                problem.MembershipId == person?.MembershipId && plan.Due == last.Due) throw Stale();
            if (plan.Due < day || person == null) throw BadPlan();
            return item with { MembershipId = person.MembershipId,
                Event = new("reassigned", day, Label(plan.Reason, 400), person.Person, plan.Due, user, now, null, false) };
        }
        if (input.Repair is { } fix)
        {
            if (!problem.Assigned(scope)) throw Denied();
            if (problem.Status != "open") throw Stale();
            if (fix.Date < last.Date || fix.Date > day) throw BadPlan();
            return item with { Event = new("reported", fix.Date, Label(fix.Work, 800), last.Responsible, last.Due,
                user, now, photo, photo != null) };
        }
        if (input.Review is not { } review) throw BadPlan();
        if (problem.Status != "reported") throw Stale();
        if (user == last.ActorId) throw Denied();
        if (review.Date < last.Date || review.Date > day) throw BadPlan();
        return item with { Event = new(review.Accepted ? "confirmed" : "returned", review.Date,
            Label(review.Note, 800), last.Responsible, last.Due, user, now, null, false) };
    }
}
