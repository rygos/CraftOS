using System.Security.Cryptography;
using System.Text;
using CraftOS.Scheduling.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class AppointmentCalendar
{
    private CalendarStore CalendarLinks => new(db, gate, calendarSession);

    public Task<CalendarConnection[]> Connections(Guid tenant, Guid company, CancellationToken ct) =>
        gate.WithActor(tenant, async actor =>
        {
            if (!actor.Owner || actor.Companies.All(c => c.Id != company)) throw Forbidden();
            List<CalendarConnection> connections = [];
            foreach (var profile in CalendarProfile.Read().Where(p => p.Matches(actor, company)))
            {
                connections.Add(await CalendarLinks.Execute(tenant, company, profile.Provider, false,
                    session => Task.FromResult(session.View()), ct));
            }
            return connections.ToArray();
        }, ct);

    public Task<CalendarLogin> BeginLink(Guid tenant, Guid company, string provider, CancellationToken ct) =>
        CalendarLinks.Execute(tenant, company, provider, true, session =>
        {
            if (session.Link.InUse || session.Link.Status == "connected") throw Conflict();
            var state = CalendarProfile.Random();
            var pending = new CalendarSecrets
            {
                State = state, Verifier = CalendarProfile.Random(), ExpiresUtc = DateTime.UtcNow.AddMinutes(5)
            };
            session.Link = new(Guid.NewGuid(), "authorizing");
            session.Protect(pending);
            return Task.FromResult(new CalendarLogin(CalendarWire.Authorize(session.Profile, pending), state));
        }, ct);

    public async Task<CalendarConnection> CompleteLink(Guid tenant, Guid company, string provider, CalendarReturn input,
        CancellationToken ct)
    {
        if (input.State is not { Length: 43 } || !CalendarWire.Text(input.Code, 4096)) throw Invalid();
        var store = CalendarLinks;
        var operation = await store.Execute(tenant, company, provider, true, session =>
        {
            if (session.Link.Status != "authorizing" || session.Link.InUse) throw Forbidden();
            var pending = session.Open();
            if (pending.ExpiresUtc <= DateTime.UtcNow || pending.State is null ||
                !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(pending.State),
                    Encoding.UTF8.GetBytes(input.State))) throw Forbidden();
            return Task.FromResult(new CalendarOperation(store, session, pending, input.Code));
        }, ct);
        return await operation.Run(null, ct);
    }

    public Task<CalendarConnection> Disconnect(Guid tenant, Guid company, string provider, CancellationToken ct) =>
        CalendarLinks.Execute(tenant, company, provider, true, session =>
        {
            // Rotate the generation even while a request is in flight. Preserve every outbox key and receipt.
            session.Link = new(Guid.NewGuid(), "disconnected");
            session.Protect(null);
            return Task.FromResult(session.View());
        }, ct);

    public Task<CalendarConnection> Queue(Guid tenant, Guid company, string provider, CalendarApproval input,
        CancellationToken ct) => CalendarLinks.Execute(tenant, company, provider, true, async session =>
    {
        if (input.Appointment == Guid.Empty || input.Revision < 1) throw Invalid();
        session.RequireActive();
        var release = await session.Release(input.Appointment, input.Revision, ct);
        var existing = session.Deliveries.Values.SingleOrDefault(r => r.Appointment == release.Appointment);
        if (existing is not null)
        {
            if (existing.Revision != release.Revision) throw Conflict();
            return session.View();
        }
        if (session.Deliveries.Count >= 32) throw Conflict();
        var ticket = Guid.NewGuid();
        session.Deliveries.Add(ticket, new(ticket, release.Appointment, release.Revision, "pending",
            release.StartUtc, release.EndUtc, release.Zone, null, null, null, null, null, null, null));
        return session.View();
    }, ct);

    public async Task<CalendarConnection> Deliver(Guid tenant, Guid company, string provider, Guid ticket,
        CancellationToken ct)
    {
        var store = CalendarLinks;
        var (operation, view) = await store.Execute(tenant, company, provider, true, async session =>
        {
            session.RequireActive();
            var row = session.Find(ticket);
            var transfer = await session.Release(row.Appointment, row.Revision, ct);
            if (transfer.StartUtc != row.StartUtc || transfer.EndUtc != row.EndUtc || transfer.Zone != row.Zone)
                throw Conflict();
            CalendarOperation? op = row.Status is "pending" or "uncertain"
                ? new(store, session, session.Open(), delivery: row, transfer: transfer) : null;
            return (op, session.View());
        }, ct);
        return operation is null ? view : await operation.Run(null, ct);
    }

    public async Task<CalendarConnection> Poll(Guid tenant, Guid company, string provider, CalendarWindow window,
        CancellationToken ct)
    {
        if (window.From.Year is < 2000 or > 2199) throw Invalid();
        var store = CalendarLinks;
        var operation = await store.Execute(tenant, company, provider, true, session =>
        {
            session.RequireActive();
            return Task.FromResult(new CalendarOperation(store, session, session.Open()));
        }, ct);
        return await operation.Run(window.From, ct);
    }

    public Task<CalendarConnection> Acknowledge(Guid tenant, Guid company, string provider, CalendarReview input,
        CancellationToken ct) => CalendarLinks.Execute(tenant, company, provider, true, session =>
    {
        session.RequireActive();
        var row = session.Find(input.Ticket);
        session.Deliveries[row.Ticket] = CalendarReconciliation.Acknowledge(row, input.Observation);
        return Task.FromResult(session.View());
    }, ct);
}
