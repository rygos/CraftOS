using System.Net;
using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

public sealed class NetworkPolicyService(IdentityDbContext db, IUserActor actor) : INetworkPolicy
{
    public async Task<bool> Admits(string? peer, CancellationToken ct)
    {
        var policy = await db.Set<NetworkPolicy>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == 1, ct);
        return policy is not null && Admits(policy, peer);
    }

    public Task<NetworkView> Read(CancellationToken ct) => Run(async () =>
    {
        var policy = await db.Set<NetworkPolicy>().SingleAsync(p => p.Id == 1, ct);
        return new NetworkView(policy.Revision, policy.Allow, policy.Deny);
    }, ct);

    public Task<NetworkView> Save(string? peer, long revision, string[]? allow, string[]? deny, CancellationToken ct) =>
        Run(async () =>
        {
            var current = await db.Set<NetworkPolicy>().SingleAsync(p => p.Id == 1, ct);
            if (!Admits(current, peer)) throw new AccountException(AccountError.Forbidden);
            if (current.Revision != revision) throw new AccountException(AccountError.Conflict);
            var proposed = new NetworkPolicy(1, checked(revision + 1), Validate(allow), Validate(deny));
            if (!Admits(proposed, peer)) throw new AccountException(AccountError.Invalid);
            db.Entry(current).CurrentValues.SetValues(proposed);
            db.Add(new NetworkAudit(proposed.Revision, actor.UserId, proposed.Allow, proposed.Deny, DateTime.UtcNow));
            await db.SaveChangesAsync(ct);
            return new NetworkView(proposed.Revision, proposed.Allow, proposed.Deny);
        }, ct);

    private Task<NetworkView> Run(Func<Task<NetworkView>> operation, CancellationToken ct)
    {
        if (!actor.CanManageUsers) throw new AccountException(AccountError.Forbidden);
        return db.Run(actor.UserId, true, operation, ct);
    }

    private static bool Admits(NetworkPolicy rules, string? peer)
    {
        if (!IPAddress.TryParse(peer, out var address)) return false;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        foreach (var value in rules.Deny)
            if (!IPNetwork.TryParse(value, out var block) || block.Contains(address)) return false;
        var admitted = rules.Allow.Length == 0;
        foreach (var value in rules.Allow)
        {
            if (!IPNetwork.TryParse(value, out var network)) return false;
            admitted |= network.Contains(address);
        }
        return admitted;
    }

    private static string[] Validate(string[]? values)
    {
        if (values is null || values.Length > 64) throw new AccountException(AccountError.Invalid);
        var normalized = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            if (value is not { Length: > 0 and <= 48 } || value.Contains('%') || !IPNetwork.TryParse(value, out var network)
                || network.BaseAddress.IsIPv4MappedToIPv6 || !value.Equals(network.ToString(), StringComparison.OrdinalIgnoreCase)
                || !normalized.Add(network.ToString())) throw new AccountException(AccountError.Invalid);
        }
        return normalized.ToArray();
    }
}
