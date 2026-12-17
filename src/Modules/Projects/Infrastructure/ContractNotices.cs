using System.Data;
using System.Text.Json;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CraftOS.Projects;

public sealed partial class OrderRegister
{
    private sealed record Dispatch(long Revision, ChangeNotice Notice);

    private Task<T> AtPortal<T>(Guid tenant, Guid grant, bool decide,
        Func<ContractParty, List<Dispatch>, Task<T>> action, CancellationToken ct) =>
        contractGrants.ForSession(tenant, grant, async party =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            try
            {
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.tenant_id', {party.TenantId.ToString()}, true),
                           set_config('craftos.actor_id', {party.UserId.ToString()}, true),
                           set_config('craftos.contract_access', 'recipient', true),
                           set_config('craftos.contract_order', {party.OrderId.ToString()}, true),
                           set_config('craftos.contract_grant', {party.GrantId.ToString()}, true),
                           set_config('craftos.contract_command', {(decide ? "decision" : "notices")}, true)
                    """, ct);
                var stream = ContractRows(tenant, party.CustomerId, party.CompanyId, party.OrderId)
                    .Where(e => e.GrantId == party.GrantId && e.RecipientId == party.UserId);
                var notices = new List<Dispatch>();
                await foreach (var row in stream.AsAsyncEnumerable().WithCancellation(ct))
                    ReadNotice(notices, row);
                var result = await action(party, notices);
                await tx.CommitAsync(ct);
                return result;
            }
            catch (Exception e) when (e.GetBaseException() is PostgresException { SqlState: "23505" or "40001" or "40P01" })
            {
                throw Stale();
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }, ct);

    private static void ReadNotice(List<Dispatch> notices, ContractEntry row)
    {
        if (row.Kind == "send")
        {
            var change = ContractHistory.Read<PostedChange>(row);
            if (change.Digest != ContractRules.Digest(change.Sheet)) throw ContractRules.Corrupt();
            notices.Add(new(row.Revision, new(change.Sheet, change.Digest, row.OccurredAt, "pending", null, null)));
            return;
        }
        var previous = notices.LastOrDefault() ?? throw ContractRules.Corrupt();
        var offer = previous.Notice;
        if (previous.Revision + 1 != row.Revision || offer.Status != "pending") throw ContractRules.Corrupt();
        if (row.Kind == "decision")
        {
            var answer = ContractHistory.Read<ChangeAnswer>(row);
            if (answer.ChangeId != offer.Sheet.Id || answer.Digest != offer.Digest) throw ContractRules.Corrupt();
            offer = offer with { Answer = answer, Status = answer.Accepted ? "accepted" : "rejected" };
        }
        else if (row.Kind == "withdraw" && ContractHistory.Read<CanceledChange>(row).ChangeId == offer.Sheet.Id)
            offer = offer with { Status = "withdrawn", WithdrawnAt = row.OccurredAt };
        else throw ContractRules.Corrupt();
        notices[^1] = previous with { Notice = offer };
    }

    public Task<CustomerChanges> Notices(Guid tenantId, Guid grantId, CancellationToken ct) =>
        AtPortal(tenantId, grantId, false, (_, offers) =>
            Task.FromResult(new CustomerChanges(offers.Select(item => item.Notice).Reverse().ToArray())), ct);

    public Task<ChangeAnswer> Decide(Guid tenantId, Guid grantId, DecideChange input, CancellationToken ct) =>
        AtPortal(tenantId, grantId, true, async (party, offers) =>
        {
            if (!input.Confirmed || input.ChangeId == Guid.Empty || input.Digest?.Length != 64) throw BadPlan();
            var dispatch = offers.SingleOrDefault(item => item.Notice.Sheet.Id == input.ChangeId) ?? throw Unknown();
            var offer = dispatch.Notice;
            if (offer.Digest != input.Digest) throw Stale();
            var name = Label(input.Name, 160);
            var comment = string.IsNullOrWhiteSpace(input.Comment) ? null : Label(input.Comment, 500);
            if (offer.Answer is { } saved)
            {
                if (saved.Accepted != input.Accepted || saved.Name != name || saved.Comment != comment) throw Stale();
                return saved;
            }
            if (offer.Status != "pending") throw Stale();
            var now = ContractNow();
            var answer = new ChangeAnswer(input.ChangeId, input.Digest, input.Accepted, name, comment, now);
            // Withdrawal and decision compete for the same next revision. At most one can take effect.
            db.Add(new ContractEntry(party.TenantId, party.OrderId, party.CompanyId, party.CustomerId,
                dispatch.Revision + 1, Guid.CreateVersion7(), "decision", party.UserId, now, party.GrantId,
                party.UserId, JsonSerializer.Serialize(answer)));
            await db.SaveChangesAsync(ct);
            return answer;
        }, ct);
}
