using CraftOS.Scheduling.Contracts.V1;
using CraftOS.Context;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

// A durable lease serializes network operations per connection. No SQL or membership lock spans HTTPS.
internal sealed class CalendarOperation
{
    private readonly CalendarStore store;
    private readonly CalendarProfile profile;
    private readonly Guid generation;
    private readonly Guid lease = Guid.NewGuid();
    private readonly CalendarSecrets initial;
    private readonly string? code;
    private readonly DeliveryStatus? delivery;
    private readonly CalendarTransfer? transfer;
    private readonly DeliveryStatus[] snapshot;
    private DateTime? credentialExpiry;

    internal CalendarOperation(CalendarStore store, CalendarSession session, CalendarSecrets initial,
        string? code = null, DeliveryStatus? delivery = null, CalendarTransfer? transfer = null)
    {
        this.store = store;
        profile = session.Profile;
        generation = session.Link.Generation;
        this.initial = initial;
        this.code = code;
        this.delivery = delivery;
        this.transfer = transfer;
        snapshot = session.Deliveries.Values.ToArray();
        // Invalidate the window in the poll lease transaction, before any provider I/O.
        // A delivery taking over an abandoned lease must not revive its predecessor's window either.
        var link = session.Link;
        if (link.Lease.HasValue || (code is null && delivery is null))
            link = link with { CheckedUtc = null, From = null, Busy = null };
        session.Link = link with { Lease = lease, Until = DateTime.UtcNow.AddSeconds(40) };
        if (code is not null)
        {
            // Consume state and verifier before the first token exchange, including when the response is lost.
            session.Link = session.Link with { Status = "working" };
            session.Protect(null);
        }
    }

    private Task<T> Bound<T>(bool write, Func<CalendarSession, Task<T>> action, CancellationToken ct) =>
        store.Execute(profile.Tenant, profile.Company, profile.Provider, write, session =>
        {
            if (!profile.Unchanged(session.Profile) || session.Link.Generation != generation ||
                session.Link.Lease != lease || !session.Link.InUse) throw Forbidden();
            return action(session);
        }, ct);

    private Task Confirm(bool creating, CancellationToken ct) => Bound(creating, async session =>
    {
        if (credentialExpiry <= DateTime.UtcNow) throw new ProviderFailure("reconnect");
        if (delivery is not null)
        {
            if (await session.Release(delivery.Appointment, delivery.Revision, ct) != transfer) throw Conflict();
            if (creating)
            {
                var current = session.Find(delivery.Ticket);
                if (current.Status != "pending") throw Conflict();
                // Commit uncertainty before POST. Every later attempt is a lookup only.
                session.Deliveries[current.Ticket] = current with { Status = "uncertain" };
            }
        }
        else if (creating) throw Forbidden();
        return true;
    }, ct);

    internal async Task<CalendarConnection> Run(DateOnly? from, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            return await Execute(from, limit.Token);
        }
        catch (ProviderFailure failure) { return await Failed(failure.Status); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return await Failed("unavailable");
        }
        catch (Exception ex) when (ex is ModuleException or OperationCanceledException)
        {
            // The old lease cannot publish data after revocation. A crashed worker's lease also expires.
            try { await Failed("unavailable"); }
            catch (ModuleException) { }
            throw;
        }
    }

    private async Task<CalendarConnection> Execute(DateOnly? from, CancellationToken ct)
    {
        var wire = new CalendarWire(profile, Confirm);
        var tokens = initial;
        if (code is not null || tokens.ExpiresUtc <= DateTime.UtcNow.AddSeconds(45))
        {
            tokens = await wire.Tokens(initial, code, ct);
            if (code is null)
            {
                // Commit a rotated refresh token before any further provider call.
                await Bound(true, session =>
                {
                    session.Protect(tokens);
                    return Task.FromResult(true);
                }, ct);
            }
        }
        if (!CalendarWire.Text(tokens.Access, 8192) || tokens.ExpiresUtc <= DateTime.UtcNow)
            throw new ProviderFailure("reconnect");
        credentialExpiry = tokens.ExpiresUtc;
        var provider = DedicatedEvents.Open(wire, tokens.Access!);
        await provider.Check(ct);
        Action<CalendarSession>? apply = null;
        if (delivery is not null && transfer is CalendarTransfer released)
        {
            var remote = await provider.Send(delivery.Ticket, released, delivery.Status == "uncertain", ct);
            var receipt = CalendarReconciliation.Receipt(delivery, remote);
            apply = session =>
            {
                if (session.Deliveries.Values.Any(d => d.Ticket != receipt.Ticket && d.ExternalId == receipt.ExternalId))
                    throw Conflict();
                session.Deliveries[receipt.Ticket] = receipt;
            };
        }
        else if (from is DateOnly day)
            apply = await CalendarReconciliation.Scan(provider, snapshot, day, ct);
        if (apply is not null) await provider.Check(ct);
        return await Bound(true, async session =>
        {
            if (delivery is not null && await session.Release(delivery.Appointment, delivery.Revision, ct) != transfer)
                throw Conflict();
            apply?.Invoke(session);
            session.Protect(tokens);
            session.Link = session.Link with { Status = "connected", Lease = null, Until = null, Failure = null };
            return session.View();
        }, ct);
    }

    private async Task<CalendarConnection> Failed(string reason)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        return await Bound(true, session =>
        {
            if (code is not null || reason is "revoked" or "missing" or "scope" or "reconnect" or "calendar")
            {
                session.Link = new(Guid.NewGuid(), reason switch
                {
                    "missing" or "calendar" => "calendar", "scope" => "scope", "revoked" => "revoked",
                    _ => "reconnect"
                });
                session.Protect(null);
            }
            else
                session.Link = session.Link with { Failure = reason, Lease = null, Until = null,
                    Busy = null, CheckedUtc = null, From = null };
            return Task.FromResult(session.View());
        }, timeout.Token);
    }
}
