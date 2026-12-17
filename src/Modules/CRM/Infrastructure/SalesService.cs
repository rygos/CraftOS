using System.Data;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

public sealed partial class CustomerService : ICustomerSales
{
    private Task<T> SalesScope<T>(Guid tenantId, Guid? customerId, string area, bool write,
        Func<CustomerScope, Task<T>> action, CancellationToken ct) =>
        InScope(tenantId, async scope =>
        {
            var rights = scope.Rights.Activity;
            var allowed = area switch
            {
                "notes" => rights.ReadNotes && (!write || rights.EditNotes),
                "prices" => rights.ReadPrices && (!write || rights.EditPrices),
                "pipeline" => rights.ReadPipeline && (!write || rights.EditPipeline),
                "feedback" => rights.ReadFeedback && (!write || rights.EditFeedback),
                "credit" => write ? scope.Creator : rights.CheckCredit,
                _ => false
            };
            if (!allowed) throw Forbidden();
            var permission = area + (write ? ".edit" : ".read");
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.crm_activity', {permission}, true),
                       set_config('craftos.crm_link', {customerId?.ToString() ?? string.Empty}, true)
                """, ct);
            if (customerId is Guid id)
            {
                if (write || area == "credit") await ActiveParty(tenantId, id, ct);
                else await Get(tenantId, id, ct);
            }
            return await action(scope);
        }, ct, write && area == "prices" ? IsolationLevel.Serializable : IsolationLevel.RepeatableRead);

    private async Task Record(CustomerScope scope, Guid id, string action, CancellationToken ct, long revision = 1)
    {
        Audit(scope, id, revision, action);
        await db.SaveChangesAsync(ct);
    }

    public Task<NoteView> Note(Guid tenantId, Guid customerId, AddNote input, CancellationToken ct) =>
        SalesScope(tenantId, customerId, "notes", true, async scope =>
        {
            var note = new ConversationNote(tenantId, Guid.CreateVersion7(), customerId,
                Text(input.Body, 1600) ?? throw Invalid(), input.Private, scope.ActorId, DateTime.UtcNow);
            db.Add(note);
            await Record(scope, note.Id, "note.created", ct);
            await db.Entry(note).ReloadAsync(ct);
            return NoteDto(note);
        }, ct);

    public Task<NoteView> NoteById(Guid tenantId, Guid customerId, Guid id, CancellationToken ct) =>
        SalesScope(tenantId, customerId, "notes", false, async scope =>
            NoteDto(await Notes(scope, customerId).SingleOrDefaultAsync(n => n.Id == id, ct) ?? throw Missing()), ct);

    public Task<NotePage> Notes(Guid tenantId, Guid customerId, Guid? after, CancellationToken ct) =>
        SalesScope<NotePage>(tenantId, customerId, "notes", false, async scope =>
        {
            var query = Notes(scope, customerId);
            if (after is Guid cursor) query = query.Where(n => n.Id.CompareTo(cursor) < 0);
            var rows = await query.OrderByDescending(n => n.Id).Take(PageSize + 1).ToArrayAsync(ct);
            return new(rows.Take(PageSize).Select(NoteDto).ToArray(), rows.Length > PageSize ? rows[PageSize - 1].Id : null);
        }, ct);

    public Task<RatingView> Feedback(Guid tenantId, Guid customerId, AddRating input, CancellationToken ct) =>
        SalesScope(tenantId, customerId, "feedback", true, async scope =>
        {
            if (input.Score is < 1 or > 5 || input.RequestId == Guid.Empty) throw Invalid();
            var comment = Text(input.Comment, 800);
            var existing = await db.Set<CustomerRating>().SingleOrDefaultAsync(r =>
                r.TenantId == tenantId && r.ActorId == scope.ActorId && r.RequestId == input.RequestId, ct);
            if (existing is not null)
            {
                if (existing.CustomerId != customerId || existing.Score != input.Score || existing.Comment != comment)
                    throw Conflict();
                return RatingDto(existing);
            }
            var row = new CustomerRating(tenantId, Guid.CreateVersion7(), customerId, input.Score,
                comment, input.RequestId, scope.ActorId, DateTime.UtcNow);
            db.Add(row);
            await Record(scope, row.Id, "feedback.created", ct);
            await db.Entry(row).ReloadAsync(ct);
            return RatingDto(row);
        }, ct);

    public Task<RatingPage> Ratings(Guid tenantId, Guid customerId, Guid? after, CancellationToken ct) =>
        SalesScope<RatingPage>(tenantId, customerId, "feedback", false, async _ =>
        {
            var query = db.Set<CustomerRating>().AsNoTracking()
                .Where(r => r.TenantId == tenantId && r.CustomerId == customerId);
            var count = await query.LongCountAsync(ct);
            var stars = await query.SumAsync(r => (long)r.Score, ct);
            if (after is Guid cursor) query = query.Where(r => r.Id.CompareTo(cursor) < 0);
            var rows = await query.OrderByDescending(r => r.Id).Take(PageSize + 1).ToArrayAsync(ct);
            return new(rows.Take(PageSize).Select(RatingDto).ToArray(), count, stars,
                rows.Length > PageSize ? rows[PageSize - 1].Id : null);
        }, ct);

    private static RatingView RatingDto(CustomerRating row) => new(row.Id, row.Score, row.Comment, row.OccurredAt);
    private static NoteView NoteDto(ConversationNote note) => new(note.Id, note.Body, note.Private, note.OccurredAt);
}
