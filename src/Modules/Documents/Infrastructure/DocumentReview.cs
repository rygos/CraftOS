using CraftOS.Documents.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Documents;

public sealed partial class DocumentService
{
    internal static DateOnly Due(string? category, DateOnly date, DateOnly today)
    {
        if (date.Year < 1900 || date > today) throw Invalid();
        return date.AddDays(category switch
        {
            "invoice" => 14,
            "contract" => 30,
            "report" => 7,
            _ => throw Invalid()
        });
    }

    public async Task<DocumentEntry> Classify(Guid tenantId, Guid id, ClassifyDocument input, CancellationToken ct)
    {
        var current = await Read(tenantId, id, ct);
        if (!current.CanClassify) throw Forbidden();
        var due = Due(input.Category, input.DocumentDate, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime));
        Guid? assigned = input.ResponsibleUserId is Guid user ? await targets.Responsible(tenantId, user, ct) : null;
        return await Scope(tenantId, "dms.classify", async actor =>
        {
            var item = await Get(actor, id, ct);
            if (!View(actor, item).CanClassify) throw Forbidden();
            var row = item.Record;
            var responsible = assigned ?? actor.MembershipId;
            if (row.Revision != input.Revision) throw Conflict();
            if (row.Category == input.Category && row.DocumentDate == input.DocumentDate && row.ResponsibleId == responsible)
                return View(actor, item) with { Labels = current.Labels };
            var revised = row with
            {
                Revision = checked(row.Revision + 1), Category = input.Category, DocumentDate = input.DocumentDate,
                ResponsibleId = responsible, DueOn = due
            };
            db.Entry(row).CurrentValues.SetValues(revised);
            await db.SaveChangesAsync(ct);
            // Schedule once in the same commit. Only the current revision is visible at its due date.
            db.Add(new ReviewNotice(tenantId, Guid.CreateVersion7(), id, revised.Revision, responsible, due));
            await db.SaveChangesAsync(ct);
            return View(actor, item) with { Labels = current.Labels };
        }, ct);
    }

    public async Task<DocumentEntry> Complete(Guid tenantId, Guid id, CompleteDocument input, CancellationToken ct)
    {
        var current = await Read(tenantId, id, ct);
        if (current.Category == null || current.Completed) throw Conflict();
        if (!current.CanComplete) throw Forbidden();
        return await Scope(tenantId, "dms.complete", async actor =>
        {
            var item = await Get(actor, id, ct);
            if (input.Revision != item.Record.Revision) throw Conflict();
            if (!View(actor, item).CanComplete) throw Forbidden();
            var revised = item.Record with { Revision = checked(item.Record.Revision + 1), CompletedAt = time.GetUtcNow().UtcDateTime };
            db.Entry(item.Record).CurrentValues.SetValues(revised);
            await db.SaveChangesAsync(ct);
            return View(actor, item) with { Labels = current.Labels };
        }, ct);
    }
}
