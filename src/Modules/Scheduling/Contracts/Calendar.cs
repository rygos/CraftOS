using System.Text.Json.Serialization;

namespace CraftOS.Scheduling.Contracts.V1;

public sealed record CalendarLabel(Guid Id, string Name);
public sealed record CalendarAccess(CalendarLabel[] Companies, bool Company, bool EditCompany, bool Personal,
    bool EditPersonal, bool Dispatch, bool EditDispatch, bool Notify)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TestCalendars { get; init; }
}
public sealed record CalendarPerson(Guid Id, string Name, string Number, Guid? BranchId, bool Active, bool Self, bool CanEdit);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CustomerChannel(Guid CustomerId, Guid ContactId, long Revision, bool Enabled);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppointmentPlan(string? Title, DateOnly Day, string? At, string? Zone, int Minutes,
    Guid? BranchId, Guid? EmployeeId, bool Private, string? Status, CustomerChannel? Channel);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewAppointments(Guid RequestId, AppointmentPlan? Plan, int Count, int EveryWeeks);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EditAppointment(long Revision, AppointmentPlan? Plan)
{
    public Guid? RequiredQualificationId { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MoveAppointment(long Revision, DateOnly Day, string? At, Guid? BranchId, Guid? EmployeeId)
{
    public Guid? RequiredQualificationId { get; init; }
}

public sealed record QualificationChoice(bool Required, Guid? CurrentId);

public sealed record CalendarReceipt(string Kind, string Status, string? Destination, string? Message);
public sealed record CalendarEntry(Guid? Id, long? Revision, DateTime StartUtc, DateTime EndUtc, Guid? EmployeeId,
    AppointmentPlan? Plan, Guid? SeriesId, int? Position, int? Count, int? EveryWeeks, DateOnly? OriginalDay,
    bool CanEdit, bool CustomerEvent, CalendarReceipt? Receipt)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool QualificationReview { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AvailabilityReview { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QualificationChoice? Qualification { get; init; }
}
public sealed record CalendarPage(DateOnly From, int Days, CalendarLabel[] Branches, CalendarPerson[] People,
    CalendarEntry[] Entries)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CalendarLabel[]? QualificationTypes { get; init; }
}

public interface IAppointmentCalendar : IDedicatedCalendar
{
    Task<CalendarAccess> Access(Guid tenant, CancellationToken ct);
    Task<CalendarPage> List(Guid tenant, Guid company, DateOnly? from, int? days, CancellationToken ct);
    Task<CalendarEntry[]> Create(Guid tenant, Guid company, NewAppointments input, CancellationToken ct);
    Task<CalendarEntry> Read(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<CalendarEntry> Move(Guid tenant, Guid company, Guid id, MoveAppointment input, CancellationToken ct);
    Task<CalendarEntry> Change(Guid tenant, Guid company, Guid id, EditAppointment input, CancellationToken ct);
}
