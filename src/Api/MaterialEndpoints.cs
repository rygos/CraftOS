using CraftOS.Inventory.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

internal static class MaterialEndpoints
{
    internal static void MapJournal(this RouteGroupBuilder levels)
    {
        var entry = levels.MapGroup("/{id:guid}");
        entry.MapGet("/journal", (Guid tenantId, Guid companyId, Guid id, string? serial, string? batch,
            string? order, Guid? before, IMaterialJournal book, CancellationToken ct) =>
                book.Journal(tenantId, companyId, id, serial, batch, order, before, ct));
        entry.MapPost("/tracking", (Guid tenantId, Guid companyId, Guid id,
            SetTracking input, IMaterialJournal book, CancellationToken ct) =>
                book.Track(tenantId, companyId, id, input, ct));
        entry.MapGet("/valuation", (Guid tenantId, Guid companyId, Guid id, DateOnly? day,
            IMaterialJournal book, CancellationToken ct) => book.Valuation(tenantId, companyId, id, day, ct));
        var prices = entry.MapGroup("/movements/{sequence:long}/prices");
        prices.MapGet("", (Guid tenantId, Guid companyId, Guid id, long sequence,
            IMaterialJournal book, CancellationToken ct) => book.Prices(tenantId, companyId, id, sequence, ct));
        prices.MapPost("", (Guid tenantId, Guid companyId, Guid id, long sequence, SetEntryPrice input,
            IMaterialJournal book, CancellationToken ct) => book.Price(tenantId, companyId, id, sequence, input, ct));
        var holds = entry.MapGroup("/reservations");
        holds.MapGet("", (Guid tenantId, Guid companyId, Guid id, string? order, bool? closed,
            Guid? after, IMaterialJournal book, CancellationToken ct) =>
                book.Reservations(tenantId, companyId, id, order, closed ?? false, after, ct));
        holds.MapGet("/{reservationId:guid}", (Guid tenantId, Guid companyId, Guid id, Guid reservationId,
            long? before, IMaterialJournal book, CancellationToken ct) =>
                book.Reservation(tenantId, companyId, id, reservationId, before, ct));
        holds.MapPost("", (Guid tenantId, Guid companyId, Guid id, ReserveQuantity input,
            IMaterialJournal book, CancellationToken ct) => book.Reserve(tenantId, companyId, id, input, ct));
        holds.MapPost("/{reservationId:guid}/release", (Guid tenantId, Guid companyId, Guid id,
            Guid reservationId, ReleaseQuantity input, IMaterialJournal book, CancellationToken ct) =>
                book.Release(tenantId, companyId, id, reservationId, input, ct));
        foreach (var action in new[] { "pick", "put-back", "issue" })
        {
            holds.MapPost("/{reservationId:guid}/" + action, (Guid tenantId, Guid companyId, Guid id, Guid reservationId,
                PickQuantity input, IMaterialJournal book, CancellationToken ct) =>
                    book.Pick(tenantId, companyId, id, reservationId, action, input, ct));
        }
    }
}
