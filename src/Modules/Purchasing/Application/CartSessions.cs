using System.Security.Cryptography;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Purchasing;

public sealed record ShopOwner(Guid Tenant, Guid Company, Guid User, Guid Membership, Guid Login);
public sealed record ShopReturn(DateOnly Issued, CartQuote[] Items);
public sealed record ShopState(ShopSession Session, ShopReturn? Basket, Guid[]? DemandIds);

public sealed class CartSessions(TimeProvider clock)
{
    private sealed class Entry(ShopOwner owner, ShopSession session, string token, string origin)
    {
        public ShopOwner Owner => owner;
        public ShopSession Session => session;
        public string Token => token;
        public string Origin => origin;
        public ShopReturn? Basket { get; set; }
        public string? Digest { get; set; }
        public TakeCart? Submitted { get; set; }
        public Guid[]? DemandIds { get; set; }
        public bool Busy { get; set; }
    }

    private readonly object sync = new();
    private readonly Dictionary<Guid, Entry> entries = [];

    public ShopSession Open(ShopOwner owner, PurchaseParty supplier, string website, Uri? shop)
    {
        var origin = shop?.GetLeftPart(UriPartial.Authority) ?? website;
        lock (sync)
        {
            var now = clock.GetUtcNow();
            foreach (var old in entries.Values.Where(e => e.Session.Expires <= now && !e.Busy).ToArray())
                entries.Remove(old.Session.Id);
            var active = entries.Values.Where(e => e.Owner == owner && e.DemandIds == null).ToArray();
            var existing = active.SingleOrDefault(e => e.Session.Supplier.Id == supplier.Id);
            if (existing != null)
            {
                if (existing.Session.Supplier == supplier && existing.Session.ShopUrl == shop?.AbsoluteUri &&
                    existing.Origin == origin && existing.Session.HookUrl.StartsWith(website + "/", StringComparison.Ordinal) &&
                    existing.Session.Expires > now)
                    return existing.Session with { Returned = existing.Basket != null };
                if (existing.Busy) throw Conflict();
                entries.Remove(existing.Session.Id);
            }
            else if (active.Length >= 4) throw Conflict();
            if (entries.Count >= 256) throw Unavailable();
            var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            var hook = website + "/api/v1/ids/return/" + token;
            if (hook.Length > 256) throw Unavailable();
            var session = new ShopSession(Guid.NewGuid(), supplier, shop?.AbsoluteUri, hook, now.AddMinutes(15));
            entries.Add(session.Id, new(owner, session, token, origin));
            return session;
        }
    }

    private Entry Pending(string token, string origin)
    {
        var entry = entries.Values.FirstOrDefault(e => e.Token == token);
        if (entry == null || entry.Origin != origin || entry.Session.Expires <= clock.GetUtcNow() || entry.Basket != null)
            throw Missing();
        return entry;
    }

    public bool Receive(string token, string origin, Func<PurchaseParty, ShopReturn> validate)
    {
        Entry entry;
        lock (sync) entry = Pending(token, origin);
        var basket = validate(entry.Session.Supplier);
        lock (sync)
        {
            Pending(token, origin).Basket = basket;
            return entry.Session.ShopUrl == null;
        }
    }

    private Entry Owned(ShopOwner owner, Guid session)
    {
        if (!entries.TryGetValue(session, out var entry) || entry.Owner != owner ||
            entry.Session.Expires <= clock.GetUtcNow()) throw Missing();
        return entry;
    }

    public ShopState Read(ShopOwner owner, Guid session)
    {
        lock (sync)
        {
            var entry = Owned(owner, session);
            return new(entry.Session, entry.Basket, entry.DemandIds);
        }
    }

    public void Reviewed(ShopOwner owner, Guid session, string? digest)
    {
        lock (sync)
        {
            var entry = Owned(owner, session);
            if (entry.Busy || entry.DemandIds != null) throw Conflict();
            entry.Digest = digest;
        }
    }

    public async Task<Guid[]> Take(ShopOwner owner, Guid session, TakeCart input,
        Func<PurchaseParty, ShopReturn, Task<Guid[]>> save)
    {
        Entry entry;
        ShopReturn basket;
        lock (sync)
        {
            entry = Owned(owner, session);
            if (!input.Confirmed || input.SupplierId != entry.Session.Supplier.Id || input.Digest == null ||
                input.Digest != entry.Digest || entry.Busy) throw Conflict();
            if (entry.DemandIds != null) return input == entry.Submitted ? entry.DemandIds : throw Conflict();
            basket = entry.Basket ?? throw Conflict();
            entry.Busy = true;
        }
        try
        {
            var ids = await save(entry.Session.Supplier, basket);
            lock (sync)
            {
                entry.Submitted = input;
                entry.DemandIds = ids;
            }
            return ids;
        }
        finally
        {
            lock (sync) entry.Busy = false;
        }
    }

    public void Cancel(ShopOwner owner, Guid session)
    {
        lock (sync)
        {
            if (Owned(owner, session).Busy) throw Conflict();
            entries.Remove(session);
        }
    }
}
