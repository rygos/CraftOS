using CraftOS.Identity.Contracts.V1;

namespace CraftOS.Identity;

public sealed class ActiveSession(IdentityDbContext db, ILoginActor actor) : IActiveSession
{
    public Task Check(CancellationToken ct) => db.WithSession(actor, _ => Task.FromResult(true), ct);
}
