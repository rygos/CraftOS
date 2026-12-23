using System.Globalization;
using System.Text.Json;
using static CraftOS.Scheduling.CalendarWire;

namespace CraftOS.Scheduling;

internal sealed record RemoteSlot(string Id, string? Version, DateTime? Start, DateTime? End,
    bool Cancelled, bool Free, string? Transaction = null);

internal abstract class DedicatedEvents(CalendarWire wire, string access)
{
    internal static DedicatedEvents Open(CalendarWire wire, string access) => wire.Profile.Google
        ? new GoogleEvents(wire, access) : new OutlookEvents(wire, access);

    protected CalendarProfile Profile => wire.Profile;
    protected string Id => Uri.EscapeDataString(Profile.CalendarId);
    protected abstract string Calendar { get; }
    protected abstract string Fields { get; }
    protected abstract RemoteSlot Read(JsonElement row);
    protected Task<JsonElement> Get(string path, CancellationToken ct) => wire.Exchange(path, access, null, ct);
    protected Task<JsonElement> Post(string path, object payload, CancellationToken ct) => wire.Exchange(path, access, payload, ct);
    internal abstract Task Check(CancellationToken ct);
    internal abstract Task<RemoteSlot[]> Window(DateTime start, DateTime end, CancellationToken ct);
    internal abstract Task<RemoteSlot> Send(Guid key, CalendarTransfer slot, bool uncertain, CancellationToken ct);

    internal async Task<RemoteSlot> ById(string id, CancellationToken ct)
    {
        if (!Opaque(id)) throw new ProviderFailure("incomplete");
        try
        {
            var item = Read(await Get($"{Calendar}/events/{Uri.EscapeDataString(id)}?{Fields}", ct));
            if (item.Id != id) throw new ProviderFailure("incomplete");
            return item;
        }
        catch (ProviderFailure failure) when (failure.Status == "missing")
        {
            // Distinguish an unavailable calendar from a deleted/moved mapping.
            await Check(ct);
            return new(id, null, null, null, true, false);
        }
    }

    protected static RemoteSlot Item(JsonElement row, string? version, DateTime? start, DateTime? end,
        bool cancelled, bool free, string? transaction = null)
    {
        var id = Field(row, "id");
        if (!Opaque(id) || version is not null && !Text(version, 256) || !cancelled && (version is null || start is null || end is null ||
            start.Value.Kind != DateTimeKind.Utc || end.Value.Kind != DateTimeKind.Utc || end <= start))
            throw new ProviderFailure("incomplete");
        return new(id!, version, cancelled ? null : start, cancelled ? null : end, cancelled, free, transaction);
    }

    protected static string Utc(DateTime time) => time.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}

internal sealed class GoogleEvents(CalendarWire wire, string access) : DedicatedEvents(wire, access)
{
    protected override string Calendar => $"/calendar/v3/calendars/{Id}";
    private const string Projection = "id,etag,status,start,end,transparency";
    protected override string Fields => "fields=" + Projection;

    internal override async Task Check(CancellationToken ct)
    {
        var calendar = await Get(Calendar + "?fields=id,summary,timeZone", ct);
        if (Field(calendar, "id") != Profile.CalendarId || Field(calendar, "summary") != CalendarProfile.Title ||
            Field(calendar, "timeZone") is not ("UTC" or "Etc/UTC")) throw new ProviderFailure("calendar");
    }

    internal override async Task<RemoteSlot[]> Window(DateTime start, DateTime end, CancellationToken ct)
    {
        var query = Query(new()
        {
            ["timeMin"] = Utc(start), ["timeMax"] = Utc(end), ["timeZone"] = "UTC",
            ["singleEvents"] = "true", ["showDeleted"] = "true", ["maxResults"] = "128",
            ["fields"] = $"nextPageToken,items({Projection})"
        });
        return await CalendarPages.Read(Calendar + "/events?" + query, Get, Read, true, ct);
    }

    internal override async Task<RemoteSlot> Send(Guid key, CalendarTransfer slot, bool uncertain, CancellationToken ct)
    {
        // The random outbox key in lowercase hex belongs to Google's base32hex alphabet.
        var id = "c" + key.ToString("N");
        if (uncertain) return await Recover(id, ct);
        try
        {
            var item = Read(await Post(Calendar + "/events?sendUpdates=none&" + Fields, new
            {
                id, summary = CalendarProfile.Title,
                start = new { dateTime = Utc(slot.StartUtc), timeZone = slot.Zone },
                end = new { dateTime = Utc(slot.EndUtc), timeZone = slot.Zone },
                reminders = new { useDefault = false }
            }, ct));
            if (item.Id != id) throw new ProviderFailure("incomplete");
            return item;
        }
        catch (ProviderFailure failure) when (failure.Status == "duplicate") { return await Recover(id, ct); }
    }

    private async Task<RemoteSlot> Recover(string id, CancellationToken ct)
    {
        var slot = await ById(id, ct);
        return slot.Cancelled ? throw new ProviderFailure("incomplete") : slot;
    }

    protected override RemoteSlot Read(JsonElement row)
    {
        var status = Field(row, "status");
        if (status is not ("confirmed" or "tentative" or "cancelled")) throw new ProviderFailure("incomplete");
        return Item(row, Field(row, "etag"), Time(Property(row, "start")), Time(Property(row, "end")),
            status == "cancelled", Field(row, "transparency") == "transparent");
    }

    private static DateTime? Time(JsonElement value)
    {
        if (Field(value, "date") is string date && DateOnly.TryParseExact(date, "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        if (Field(value, "dateTime") is not string stamp || stamp.Length < 20 ||
            !stamp.EndsWith('Z') && stamp[^6] is not ('+' or '-') ||
            !DateTimeOffset.TryParseExact(stamp, ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return null;
        return parsed.UtcDateTime;
    }
}

internal sealed class OutlookEvents(CalendarWire wire, string access) : DedicatedEvents(wire, access)
{
    protected override string Calendar => $"/v1.0/me/calendars/{Id}";
    protected override string Fields => "$select=id,changeKey,start,end,isCancelled,showAs,transactionId";

    internal override async Task Check(CancellationToken ct)
    {
        var calendar = await Get(Calendar + "?$select=id,name,canEdit,isDefaultCalendar", ct);
        if (Field(calendar, "id") != Profile.CalendarId || Field(calendar, "name") != CalendarProfile.Title ||
            Property(calendar, "canEdit").ValueKind != JsonValueKind.True ||
            Property(calendar, "isDefaultCalendar").ValueKind != JsonValueKind.False)
            throw new ProviderFailure("calendar");
    }

    internal override async Task<RemoteSlot[]> Window(DateTime start, DateTime end, CancellationToken ct)
    {
        var query = Query(new() { ["startDateTime"] = Utc(start), ["endDateTime"] = Utc(end) });
        return await CalendarPages.Read($"{Calendar}/calendarView?{query}&$top=128&{Fields}", Get, Read, false, ct);
    }

    internal override async Task<RemoteSlot> Send(Guid key, CalendarTransfer slot, bool uncertain, CancellationToken ct)
    {
        var transaction = key.ToString("D");
        if (uncertain)
        {
            // Do not assume a provider retention period for transactionId. Never issue a blind second POST.
            var matches = (await Window(slot.StartUtc, slot.EndUtc, ct)).Where(r => r.Transaction == transaction).ToArray();
            return matches.Length == 1 && !matches[0].Cancelled ? matches[0] : throw new ProviderFailure("incomplete");
        }
        var item = Read(await Post(Calendar + "/events", new
        {
            transactionId = transaction, subject = CalendarProfile.Title, isReminderOn = false,
            start = new { dateTime = Utc(slot.StartUtc)[..^1], timeZone = "UTC" },
            end = new { dateTime = Utc(slot.EndUtc)[..^1], timeZone = "UTC" }
        }, ct));
        if (item.Transaction != transaction) throw new ProviderFailure("incomplete");
        return item;
    }

    protected override RemoteSlot Read(JsonElement row)
    {
        var cancelled = Property(row, "isCancelled").ValueKind;
        if (cancelled is not (JsonValueKind.True or JsonValueKind.False)) throw new ProviderFailure("incomplete");
        return Item(row, Field(row, "changeKey"), Time(Property(row, "start")), Time(Property(row, "end")),
            cancelled == JsonValueKind.True, Field(row, "showAs") == "free", Field(row, "transactionId"));
    }

    private static DateTime? Time(JsonElement value) => Field(value, "timeZone") == "UTC" &&
        DateTime.TryParseExact(Field(value, "dateTime"), ["yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"],
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc)
        ? utc : null;
}
