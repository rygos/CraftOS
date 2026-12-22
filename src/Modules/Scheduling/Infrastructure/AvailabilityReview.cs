namespace CraftOS.Scheduling;

public sealed partial class AppointmentCalendar
{
    private async Task<bool> Unavailable(CalendarScope scope, Guid[] people, DateTime start, DateTime end,
        CancellationToken ct) =>
        (await availability.Unavailable(scope.Tenant, scope.Company, people, start, end, ct)).Length != 0;

    private sealed record AvailabilityStatus(HashSet<Guid> Busy, HashSet<Guid> Review, string[]? UncertainDuties);

    // Read the whole visible assignment, even if only a small part is inside the capacity query.
    // The assignment flag, the free/busy value and the duty summary have different time horizons.
    private async Task<AvailabilityStatus> Availability(CalendarScope scope, Occupied[] rows, CancellationToken ct,
        (DateTime Start, DateTime End)? capacity = null)
    {
        var now = DateTime.UtcNow;
        var appointments = rows.Where(x => x.Row.EmployeeId.HasValue && !x.Row.Cancelled &&
            x.Row.PrivateMemberId is null && x.Row.EndUtc > now && scope.CanRead(x.Row) &&
            (x.Booking is null || scope.Resources is not null)).ToArray();
        var people = BusyPeople(appointments);
        if (capacity.HasValue) people.UnionWith(scope.Roster.People.Where(p => p.Active).Select(p => p.Id));
        if (people.Count == 0) return new([], [], null);

        var from = appointments.Select(x => x.Row.StartUtc).Append(capacity?.Start ?? DateTime.MaxValue).Min();
        var until = appointments.Select(x => x.Row.EndUtc).Append(capacity?.End ?? DateTime.MinValue).Max();
        var blocks = await availability.Unavailable(scope.Tenant, scope.Company, [.. people], from, until, ct);
        var busy = capacity is { } window
            ? blocks.Where(b => b.StartUtc < window.End && b.EndUtc > window.Start).Select(b => b.EmployeeId).ToHashSet()
            : new HashSet<Guid>();
        var byPerson = blocks.ToLookup(b => b.EmployeeId);
        var review = new HashSet<Guid>();
        var uncertain = new HashSet<string>();
        foreach (var (row, booking) in appointments)
        {
            var crew = booking?.Members ?? [row.EmployeeId!.Value];
            var remaining = row.StartUtc < now ? now : row.StartUtc;
            foreach (var block in crew.SelectMany(person => byPerson[person]))
            {
                if (block.EndUtc <= remaining || row.EndUtc <= block.StartUtc) continue;
                review.Add(row.Id);
                if (capacity is { } query && query.End > remaining && query.Start < row.EndUtc &&
                    block.StartUtc < query.End && query.Start < block.EndUtc && booking is not null &&
                    Details(booking).Requirements.DutyType is string type) uncertain.Add(type);
            }
        }
        return new(busy, review, uncertain.Count == 0 ? null : uncertain.Order(StringComparer.Ordinal).ToArray());
    }
}
