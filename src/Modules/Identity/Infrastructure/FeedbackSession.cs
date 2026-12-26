using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

// Construct for one verified request before any release-lock wait. Neither the
// generation nor access ID leaves Identity. Deliberately no public operation.
public sealed class FeedbackSession(DbContextOptions<IdentityDbContext> options, ILoginActor actor) : IFeedbackSession
{
    // AccountScope reads its actor across multiple awaits. Always query with
    // the original immutable identity, even if the request is erroneously reused.
    private sealed class Original(ILoginActor source) : ILoginActor
    {
        public Guid UserId { get; } = source.UserId;
        public Guid AccessId { get; } = source.AccessId;
        public string? AccessDigest { get; } = source.AccessDigest;
        public AccessKind Kind { get; } = source.Kind;
        public bool CanManageUsers => false;
    }

    private readonly Original original = new(actor);

    private bool SameSession() => original.Kind == AccessKind.Session && original.UserId != Guid.Empty &&
        original.AccessId != Guid.Empty && original.AccessDigest is { Length: 64 } &&
        actor.Kind == AccessKind.Session && actor.UserId == original.UserId &&
        actor.AccessId == original.AccessId && actor.AccessDigest == original.AccessDigest;

    async Task IFeedbackSession.WithFeedbackSession(Guid expectedUser,
        Func<Func<CancellationToken, Task>, Task> complete, CancellationToken ct)
    {
        if (expectedUser != original.UserId || !SameSession()) throw new AccountException(AccountError.Unauthorized);
        // The ordinary permission reader and account registry use their request
        // context independently. Never nest a transaction on their connection.
        await using var held = new IdentityDbContext(options);
        await held.WithSession(original, async account =>
        {
            if (account.Id != original.UserId || !account.Enabled || !SameSession())
                throw new AccountException(AccountError.Unauthorized);
            var open = true;
            async Task Recheck(CancellationToken token)
            {
                if (!open || !SameSession()) throw new AccountException(AccountError.Unauthorized);
                ct.ThrowIfCancellationRequested();
                var grant = await held.Set<AccessGrant>().AsNoTracking()
                    .Where(g => g.Id == original.AccessId && g.UserId == original.UserId &&
                        g.TenantId == null && g.MembershipId == null && g.RevokedAt == null &&
                        g.Digest == original.AccessDigest)
                    .Select(g => new { g.ExpiresAt, g.AbsoluteEnd }).SingleOrDefaultAsync(token);
                // Sample time after the query as well as after all downstream waits.
                var now = DateTime.UtcNow;
                if (grant is null || grant.ExpiresAt <= now || grant.AbsoluteEnd <= now || !open || !SameSession())
                    throw new AccountException(AccountError.Unauthorized);
            }
            try
            {
                await Recheck(ct);
                await complete(Recheck);
                return true;
            }
            finally { open = false; }
        }, ct, holdAccountStatus: true);
    }
}
