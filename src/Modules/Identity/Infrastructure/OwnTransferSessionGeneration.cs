using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

// Own-only capture candidate. No foreign account/session argument, no API or
// DI registration. The actual personal digest is checked by existing Identity
// transaction after its account lock. A future transfer adapter must then
// acquire the shared generation lock and recheck this exact generation before
// committing a vote; do not call WithSession after taking that lock.
internal static class OwnTransferSessionGeneration
{
    private sealed class CaptureRow
    {
        public Guid AccountId { get; set; }
        public Guid SessionId { get; set; }
        public Guid GenerationId { get; set; }
        public DateTime GeneratedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public DateTime AbsoluteEnd { get; set; }
        public DateTime ServerNow { get; set; }
    }

    internal static Task<PersonalSessionGeneration?> Read(IdentityDbContext db, ILoginActor actor, CancellationToken ct) =>
        db.WithSession<PersonalSessionGeneration?>(actor, async account =>
        {
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.generation_operation', 'identity.period_transfer_capture', true),
                       set_config('craftos.generation_capture_session', {actor.AccessId.ToString()}, true)
                """, ct);
            var row = await db.Database.SqlQuery<CaptureRow>($"""
                SELECT account_id AS "AccountId", session_id AS "SessionId", generation_id AS "GenerationId",
                       generated_at AS "GeneratedAt", expires_at AS "ExpiresAt", absolute_end AS "AbsoluteEnd",
                       clock_timestamp() AS "ServerNow"
                FROM identity.personal_session_generation
                WHERE account_id={account.Id} AND session_id={actor.AccessId} AND ended_at IS NULL
                """).SingleOrDefaultAsync(ct);
            if (row is null) return null; // Legacy cannot be inferred from its source grant.
            var generation = new PersonalSessionGeneration(row.AccountId, row.SessionId, row.GenerationId,
                row.GeneratedAt, row.ExpiresAt, row.AbsoluteEnd, null, null);
            return generation.UsableFor(account.Id, actor.AccessId, row.ServerNow) ? generation : null;
        }, ct);
}
