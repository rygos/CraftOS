using System.Text.Json;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Scheduling;
using CraftOS.Scheduling.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class MobileOrdersTests
{
    private readonly Guid branch = Guid.NewGuid(), employee = Guid.NewGuid(), lead = Guid.NewGuid(), team = Guid.NewGuid();

    private (Appointment Row, Allocation Booking, MobileWorker Person) Sample(bool crew)
    {
        var date = new DateTime(2031, 2, 3, 10, 0, 0, DateTimeKind.Utc);
        var plan = new AppointmentPlan("A-01", DateOnly.FromDateTime(date), "10:00", "UTC", 60, branch,
            crew ? lead : employee, false, "planned", null);
        var row = new Appointment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 3, Guid.NewGuid(), 1, 1, 1,
            plan.Day, plan.EmployeeId, null, date, date.AddHours(1), false, JsonSerializer.Serialize(plan),
            Guid.NewGuid(), date.AddDays(-1));
        var details = new { Requirements = new WorkResources(crew ? team : null, null, null, []), Owners = new { } };
        return (row, new(row.TenantId, row.CompanyId, row.Id, row.Revision, crew ? [lead, employee] : [employee],
            JsonSerializer.Serialize(details), row.ActorId, row.OccurredAt), new(employee, 1, Guid.NewGuid(), branch, team));
    }

    [Fact]
    public void PreviewDoesNotInheritFounderAuthority()
    {
        var company = Guid.NewGuid();
        string[] rights = ["crm.customers.read", "crm.properties.read", "projects.directory.read",
            "projects.orders.read", "scheduling.mobile.assign", "scheduling.dispatch.read",
            "scheduling.dispatch.edit", "scheduling.resources.read", "scheduling.resources.book",
            "projects.directory.edit"];
        ModuleActor Actor(bool owner, string? missing = null) =>
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), owner,
                rights.Where(r => r != missing).ToHashSet(), [new(company, "Test")]);
        Assert.True(MobileOrders.MayPreview(Actor(false), company));
        Assert.False(MobileOrders.MayPreview(Actor(true), company));
        Assert.False(MobileOrders.MayPreview(Actor(false), Guid.NewGuid()));
        foreach (var right in rights) Assert.False(MobileOrders.MayPreview(Actor(false, right), company));
    }

    [Fact]
    public void PreviewNeverTruncatesOrRepairsTheRecordedCrew()
    {
        var (_, booking, _) = Sample(true);
        Guid[] full = [lead, .. Enumerable.Range(1, 49).Select(_ => Guid.NewGuid())];
        Assert.Equal(team, AppointmentCalendar.DispatchTeam(booking with { Members = full }, lead));
        Guid[][] malformed = [[], [employee], [lead, lead], [lead, Guid.Empty], [.. full, employee]];
        foreach (var members in malformed)
            Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() =>
                AppointmentCalendar.DispatchTeam(booking with { Members = members }, lead)).Failure);
    }

    [Fact]
    public void NeitherTeamRosterNorLeadAloneProvesTheBooking()
    {
        var (row, booking, person) = Sample(true);
        Assert.True(AppointmentCalendar.BookedFor(row, booking, team, person));
        Assert.False(AppointmentCalendar.BookedFor(row, booking with { Members = [lead] }, team, person));
        Assert.False(AppointmentCalendar.BookedFor(row, booking with { Members = [employee] }, team, person));
        Assert.False(AppointmentCalendar.BookedFor(row, booking, null, person));
        Assert.False(AppointmentCalendar.BookedFor(row, booking, team, person with { TeamId = Guid.NewGuid() }));
        Assert.False(AppointmentCalendar.BookedFor(row, booking, team, person with { BranchId = Guid.NewGuid() }));
    }

    [Fact]
    public void EveryBookingKeyAndTheLiveAppointmentMustMatch()
    {
        var (row, booking, person) = Sample(false);
        Assert.True(AppointmentCalendar.BookedFor(row, booking, null, person));
        foreach (var other in new[]
        {
            booking with { TenantId = Guid.NewGuid() }, booking with { CompanyId = Guid.NewGuid() },
            booking with { AppointmentId = Guid.NewGuid() }, booking with { Revision = 2 },
            booking with { Members = [employee, lead] }
        }) Assert.False(AppointmentCalendar.BookedFor(row, other, null, person));
        Assert.False(AppointmentCalendar.BookedFor(row with { Cancelled = true }, booking, null, person));
        Assert.False(AppointmentCalendar.BookedFor(row with { PrivateMemberId = Guid.NewGuid() }, booking, null, person));
        Assert.False(AppointmentCalendar.BookedFor(row with { EmployeeId = lead }, booking, null, person));
    }

    [Fact]
    public void AnIndividualSlotNeedsDirectResponsibilityAndAnExactPackage()
    {
        var task = new ReleasedTask(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", Guid.NewGuid(), false);
        bool Visible(ReleasedTask candidate, Guid? bookedTeam) => MobileOrders.Matches(candidate,
            task.TaskId, task.PackageId, task.OrderId, task.SiteId, bookedTeam);
        Assert.False(Visible(task, null));
        Assert.True(Visible(task with { Direct = true }, null));
        Assert.True(Visible(task, team));
        Assert.False(Visible(task with { TaskId = Guid.NewGuid() }, team));
        Assert.False(Visible(task with { PackageId = Guid.NewGuid() }, team));
        Assert.False(Visible(task with { OrderId = Guid.NewGuid() }, team));
        Assert.False(Visible(task with { SiteId = Guid.NewGuid() }, team));
    }
}
