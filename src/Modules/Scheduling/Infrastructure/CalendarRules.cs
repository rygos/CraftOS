using System.Globalization;
using CraftOS.Scheduling.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public static class CalendarRules
{
    internal static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static AppointmentPlan Validate(AppointmentPlan? plan, bool creating)
    {
        if (plan is null || string.IsNullOrWhiteSpace(plan.Title) || plan.Title.Length > 120 ||
            plan.Title.Any(char.IsControl) || plan.Day.Year is < 2000 or > 2199 ||
            plan.Zone is not ("Europe/Berlin" or "Europe/London" or "UTC") ||
            plan.Minutes is < 5 or > 1440 || plan.EmployeeId == Guid.Empty || plan.BranchId == Guid.Empty ||
            plan.Status is not ("planned" or "confirmed" or "cancelled") || (creating && plan.Status == "cancelled") ||
            (plan.Private && (plan.EmployeeId is null || plan.Channel is not null))) throw Invalid();
        if (plan.Channel is { } channel && (channel.CustomerId == Guid.Empty || channel.ContactId == Guid.Empty ||
            channel.Revision <= 0)) throw Invalid();
        return plan with { Title = plan.Title.Trim() };
    }

    public static DateTime Start(DateOnly day, string? time, string? zone)
    {
        if (day.Year is < 2000 or > 2199 || zone is not ("Europe/Berlin" or "Europe/London" or "UTC") ||
            !TimeOnly.TryParseExact(time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value))
            throw Invalid();
        var local = day.ToDateTime(value);
        var region = TimeZoneInfo.FindSystemTimeZoneById(zone);
        if (region.IsAmbiguousTime(local) || region.IsInvalidTime(local)) throw Invalid();
        return TimeZoneInfo.ConvertTimeToUtc(local, region);
    }

    public static AppointmentPlan[] Series(NewAppointments input)
    {
        if (input.RequestId == Guid.Empty || input.Count is < 1 or > 52 ||
            input.EveryWeeks is < 1 or > 4 || (input.Count == 1 && input.EveryWeeks != 1)) throw Invalid();
        var first = Validate(input.Plan, true);
        return Enumerable.Range(0, input.Count).Select(i =>
            first with { Day = first.Day.AddDays(7 * i * input.EveryWeeks) }).ToArray();
    }

    public static AppointmentPlan Move(AppointmentPlan plan, MoveAppointment change)
    {
        var instant = Start(change.Day, change.At, "Europe/Berlin");
        var local = TimeZoneInfo.ConvertTimeFromUtc(instant, TimeZoneInfo.FindSystemTimeZoneById(plan.Zone!));
        var moved = plan with
        {
            Day = DateOnly.FromDateTime(local),
            At = local.ToString("HH:mm", CultureInfo.InvariantCulture),
            BranchId = change.BranchId,
            EmployeeId = change.EmployeeId
        };
        if (Start(moved.Day, moved.At, moved.Zone) != instant) throw Invalid();
        return moved;
    }

    public static string? Notice(string? previous, string current) => (previous, current) switch
    {
        ("confirmed", "cancelled") => "cancellation",
        ("confirmed", "confirmed") => "change",
        (_, "confirmed") => "confirmation",
        _ => null
    };

    internal static string Message(string kind, AppointmentPlan plan)
    {
        var label = kind switch
        {
            "confirmation" => "Termin bestätigt",
            "change" => "Termin geändert",
            "cancellation" => "Termin abgesagt",
            _ => throw Invalid()
        };
        return FormattableString.Invariant($"{label} am {plan.Day:dd.MM.yyyy} um {plan.At} Uhr ({plan.Zone}).");
    }
}
