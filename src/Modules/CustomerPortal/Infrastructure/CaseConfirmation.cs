using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.CustomerPortal;

public sealed partial class CaseService
{
    public async Task<CaseLink> Send(Guid tenantId, Guid customerId, Guid orderId, Guid grantId,
        ShareConfirmation input, CancellationToken ct)
    {
        if (input.Digest?.Length != 64 || input.UserId == Guid.Empty || !input.Confirmed) throw Invalid();
        var copy = await documents.Inspect(tenantId, customerId, orderId, ct);
        if (!copy.IssuedAt.HasValue) throw Conflict();
        if (!copy.CanSend) throw Forbidden();
        if (copy.Digest != input.Digest) throw Conflict();
        return await Manage(tenantId, customerId, orderId, true, async (scope, row, grants) =>
        {
            if (!scope.Rights.Activity.SendOrderConfirmations) throw Forbidden();
            var grant = await grants.SingleOrDefaultAsync(g => g.Id == grantId && g.UserId == input.UserId, ct)
                ?? throw Missing();
            if (grant.UserId == scope.ActorId || !await principal.IsEnabled(input.UserId, ct)) throw Missing();
            var existing = await db.Set<DeliveredConfirmation>().AsNoTracking()
                .SingleOrDefaultAsync(m => m.TenantId == tenantId && m.GrantId == grantId, ct);
            if (existing != null)
            {
                if (existing.Digest != input.Digest || existing.OrderId != row.Id) throw Conflict();
                return View(grant) with { ConfirmationSentAt = existing.SentAt };
            }
            var item = new DeliveredConfirmation(tenantId, grantId, row.Id, scope.ActorId, DateTime.UtcNow,
                copy.IssuedAt.Value, JsonSerializer.Serialize(copy.Letter), copy.Digest);
            db.Add(item);
            await db.SaveChangesAsync(ct);
            await db.Entry(item).ReloadAsync(ct);
            return View(grant) with { ConfirmationSentAt = item.SentAt };
        }, ct);
    }

    public async Task<byte[]> Confirmation(Guid tenantId, Guid grantId, CancellationToken ct)
    {
        Task<DeliveredConfirmation> Read() => Session(tenantId, async (_, grants) =>
        {
            var grant = await grants.SingleOrDefaultAsync(g => g.Id == grantId, ct) ?? throw Missing();
            return await db.Set<DeliveredConfirmation>().AsNoTracking().SingleOrDefaultAsync(m =>
                m.TenantId == tenantId && m.GrantId == grantId && m.OrderId == grant.OrderId, ct) ?? throw Missing();
        }, ct);
        var row = await Read();
        var letter = JsonSerializer.Deserialize<OrderLetter>(row.Content);
        if (letter == null || letter.OrderId != row.OrderId ||
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(row.Content))) != row.Digest)
            throw new CustomerException(CustomerError.Unavailable);
        var pdf = printer.Print(letter, row.IssuedAt);
        await Read();
        return pdf;
    }
}
