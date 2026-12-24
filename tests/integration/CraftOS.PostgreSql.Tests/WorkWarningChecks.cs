using CraftOS.Context;
using CraftOS.HumanResources;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

// Only tenant membership and the organization are synthetic. HR and TimeTracking use their
// migrations, separate runtime connections, real versioned assignments and correction decisions.
internal static class WorkWarningChecks
{
    private sealed record Gate(ModuleActor Actor) : ITenantGate
    {
        public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
            tenantId == Actor.TenantId ? action(Actor) : throw ModuleException.Missing();
    }

    private sealed record Organization(Guid Branch, ModuleActor[] Members) : IWorkplaceDirectory
    {
        public Task<Workplace> Read(Guid tenant, Guid company, bool includeAccounts, CancellationToken ct) =>
            Task.FromResult(new Workplace([new(Branch, "N", "Nord")], [], includeAccounts
                ? Members.Select(a => new StaffAccount(a.MembershipId, "Test")).ToArray() : []));
    }

    private sealed record Binding(Organization Organization, ICorrectionEmployee Employees) : ICorrectionScope
    {
        public Task<Guid?> Branch(Guid tenant, Guid company, Guid employee, Guid user, Guid membership,
            CancellationToken ct) =>
            Organization.Members.Any(m => m.UserId == user && m.MembershipId == membership)
                ? Employees.CurrentBranch(tenant, company, employee, membership, ct) : Task.FromResult<Guid?>(null);
    }

    private sealed class Accounts(ModuleActor[] members) : IWarningAccounts
    {
        internal Guid? Suspended { get; set; }

        public Task<bool> Enabled(Guid user, CancellationToken ct) => Task.FromResult(user != Suspended);

        public Task<IReadOnlyDictionary<Guid, Guid>> Members(Guid tenant, Guid company, Guid[] memberships,
            CancellationToken ct) => Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(members
                .Where(a => a.TenantId == tenant && a.Companies.Any(c => c.Id == company) &&
                    memberships.Contains(a.MembershipId)).ToDictionary(a => a.MembershipId, a => a.UserId));
    }

    private sealed class LockedModels(HumanResourcesDbContext hr, IOwnWorkModels models) : IOwnWorkModels
    {
        public async Task<AssignedWorkModel[]> ForDay(Guid tenant, Guid company, Guid employee, DateOnly day,
            DateOnly first, DateOnly last, CancellationToken ct)
        {
            // An independent connection cannot acquire either conflicting lock during the real read.
            var staff = $"{tenant:N}/{company:N}";
            var person = $"{staff}/{employee:N}";
            Assert.False(await hr.Database.SqlQuery<bool>($"""
                SELECT pg_try_advisory_xact_lock(hashtext('craftos.personnel'), hashtext({staff})) AS "Value"
                """).SingleAsync(ct));
            Assert.False(await hr.Database.SqlQuery<bool>($"""
                SELECT pg_try_advisory_xact_lock(hashtext('craftos.time_tracking'), hashtext({person})) AS "Value"
                """).SingleAsync(ct));
            return await models.ForDay(tenant, company, employee, day, first, last, ct);
        }
    }

    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        var options = new DbContextOptionsBuilder<HumanResourcesDbContext>();
        HumanResourcesDbContext.Configure(options, connectionString);
        await using var hr = new HumanResourcesDbContext(options.Options);
        await hr.Database.OpenConnectionAsync(ct);
        await hr.Database.ExecuteSqlRawAsync("""
            CREATE ROLE craftos_personnel_owner NOLOGIN;
            CREATE SCHEMA personnel AUTHORIZATION craftos_personnel_owner;
            GRANT USAGE ON SCHEMA personnel TO craftos_host_runtime;
            SET ROLE craftos_personnel_owner;
            """, ct);
        await hr.Database.MigrateAsync("20261222223502_WorkModels", ct);
        await hr.Database.MigrateAsync("20261223062841_WarningRules", ct);
        Assert.False(hr.Database.HasPendingModelChanges());
        await hr.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        Assert.True(await hr.Database.SqlQueryRaw<bool>(
            "SELECT personnel.warning_rules_ok() AS \"Value\"").SingleAsync(ct));
        await using var db = new TimeTrackingDbContext(TimeTrackingDbContext.Configure(connectionString));
        await db.Database.OpenConnectionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);

        var tenant = Guid.NewGuid();
        var company = Guid.NewGuid();
        Gate Member(params string[] rights) => new(new(tenant, Guid.NewGuid(), Guid.NewGuid(), false,
            new HashSet<string>(rights) { "timetracking.self.read" }, [new(company, "Testbetrieb")]));
        var self = Member("timetracking.self.write", "timetracking.self.correct", "timetracking.self.evaluate");
        var editor = Member("personnel.staff.read", "personnel.staff.edit", "personnel.accounts.assign",
            "personnel.workmodels.read", "personnel.workmodels.edit",
            "timetracking.corrections.read", "timetracking.corrections.decide",
            "timetracking.warnings.read", "timetracking.warnings.acknowledge");
        var organization = new Organization(Guid.NewGuid(), [self.Actor, editor.Actor]);
        var directory = new EmployeeDirectory(hr, editor, organization);
        var staff = new EmployeeDirectory(hr, self, organization);
        Task<EmployeeView> Register(Gate gate, string number) => directory.Register(tenant, company, new(number,
            new("Test", "Montage", organization.Branch, null, true, gate.Actor.MembershipId, true)), ct);
        var person = await Register(self, "A-1");
        await Register(editor, "B-2");
        var sheets = new OwnTimesheets(db, self, staff);
        var days = new OwnWorkDay(db, sheets, new LockedModels(hr, staff));
        var requests = new TimeCorrections(db, sheets, new Binding(organization, staff));
        var reviews = new TimeCorrections(db, new OwnTimesheets(db, editor, directory),
            new Binding(organization, directory));
        var accounts = new Accounts(organization.Members);
        var warnings = new WorkWarnings(db, new OwnTimesheets(db, editor, directory), directory, accounts, TimeProvider.System);

        var monday = new DateOnly(2027, 1, 4);
        var tuesday = monday.AddDays(1);
        Task<WorkDayEvaluation> Read(DateOnly day) => days.EvaluateWithBasis(tenant, company, day, ct);
        const string start = "2027-01-04T21:00:00Z";
        const string end = "2027-01-04T23:00:00.0000001Z";
        var prior = await sheets.Record(tenant, company, new(Guid.NewGuid(),
            "2027-01-04T11:30:00Z", "2027-01-04T13:00:00Z",
            [new("Work", "2027-01-04T11:30:00Z", "2027-01-04T12:30:00Z"),
             new("Travel", "2027-01-04T12:30:00Z", "2027-01-04T13:00:00Z")]), ct);
        var shift = await sheets.Record(tenant, company, new(Guid.NewGuid(), start, end, [new("Work", start, end)]), ct);
        var first = await directory.CreateModel(tenant, company, new("Prüfwoche", new(110, 120, 0, 0, 0, 0, 0),
            true, true, false, 110, 600), ct);
        var early = await directory.AssignModel(tenant, company, person.Id, new(first.Id, 1, monday, tuesday), ct);
        Assert.Empty((await Read(tuesday)).Warnings);
        var second = await directory.ReviseModel(tenant, company, first.Id,
            new(1, first.Details with { Targets = first.Details.Targets with { Tuesday = 90 } }), ct);
        var late = await directory.AssignModel(tenant, company, person.Id,
            new(second.Id, 2, tuesday, tuesday.AddDays(1)), ct);
        var baseline = await Read(tuesday);
        Assert.Equal("1", baseline.View.TotalsTicks.Work);
        Assert.Equal(2, baseline.Warnings.Count);
        Assert.Equal(baseline.Warnings, (await Read(monday)).Warnings);
        var rest = baseline.Warnings[0];
        var maximum = baseline.Warnings[1];
        Assert.Equal(new TimesheetKey(tenant, company, person.Id, shift.Sheet.Id), rest.Current.Key);
        Assert.Equal(prior.Sheet.Id, rest.Previous!.Value.Key.Id);
        Assert.Null(maximum.Previous);
        Assert.Equal(TimeSpan.FromHours(8), rest.Warning.Actual);
        Assert.Equal(TimeSpan.FromHours(2).Ticks + 1, maximum.Warning.Actual.Ticks);
        Assert.Equal(new WarningModel(early.Id, 1, first.Id, 1), maximum.Models[0]);
        Assert.Equal(new WarningModel(late.Id, 1, second.Id, 2), maximum.Models[1]);

        Task<WorkWarningPage> Queue() => warnings.Read(tenant, company, tuesday, null, ct);
        Task<WarningResult> Acknowledge(AcknowledgeWarning input) =>
            warnings.Acknowledge(tenant, company, tuesday, input, ct);
        var open = await Queue();
        Assert.True(open.CanAcknowledge);
        Assert.Equal(baseline.View.Shifts.Single().Warnings, open.Items.Select(i => i.Warning));
        Assert.All(open.Items, item => Assert.False(item.Warning.Acknowledged));
        var inputs = open.Items.Select(i => new AcknowledgeWarning(Guid.NewGuid(), i.Subject, i.Warning.Reference)).ToArray();
        foreach (var input in inputs)
        {
            var recorded = await Acknowledge(input);
            Assert.True(recorded.Created);
            var repeated = await Acknowledge(input);
            Assert.False(repeated.Created);
            Assert.Equal(recorded.Receipt, repeated.Receipt);
        }
        Assert.All((await Read(monday)).View.Shifts.Last().Warnings, w => Assert.True(w.Acknowledged));
        accounts.Suspended = self.Actor.UserId;
        Assert.Empty((await Queue()).Items);
        Assert.Equal(Failure.NotFound, (await Assert.ThrowsAsync<ModuleException>(() => Acknowledge(inputs[0]))).Failure);
        accounts.Suspended = editor.Actor.UserId;
        Assert.Equal(Failure.Forbidden, (await Assert.ThrowsAsync<ModuleException>(Queue)).Failure);
        Assert.Equal(Failure.Forbidden, (await Assert.ThrowsAsync<ModuleException>(() => Acknowledge(inputs[0]))).Failure);
        accounts.Suspended = null;
        Assert.Equal(Failure.Conflict, (await Assert.ThrowsAsync<ModuleException>(() =>
            Acknowledge(inputs[1] with { RequestId = Guid.NewGuid() }))).Failure);
        Assert.Empty(await db.Set<WarningAcknowledgement>().Select(w => w.BasisKey).ToArrayAsync(ct));

        var third = await directory.ReviseModel(tenant, company, first.Id,
            new(2, second.Details with { Name = "Neue Anzeige" }), ct);
        Assert.Equal(baseline.Warnings, (await Read(tuesday)).Warnings);
        var request = await requests.Request(tenant, company, prior.Sheet.Id,
            new(Guid.NewGuid(), 0, "2027-01-04T12:15:00Z", "Test"), ct);
        Assert.Equal(baseline.Warnings, (await Read(tuesday)).Warnings);
        await reviews.Decide(tenant, company, request.Receipt.Id, new(Guid.NewGuid(), true), ct);
        var changed = await Read(tuesday);
        Assert.Equal(changed.Warnings, (await Read(monday)).Warnings);
        Assert.Equal(maximum, changed.Warnings[1]);
        Assert.Equal(rest.Warning, changed.Warnings[0].Warning);
        Assert.NotEqual(rest, changed.Warnings[0]);
        Assert.Equal(new WarningShift(rest.Previous.Value.Key, 1, request.Receipt.Id), changed.Warnings[0].Previous);
        var after = await Queue();
        Assert.False(after.Items[0].Warning.Acknowledged);
        Assert.True(after.Items[1].Warning.Acknowledged);
        Assert.NotEqual(inputs[0].Reference, after.Items[0].Warning.Reference);
        Assert.Equal(inputs[1].Reference, after.Items[1].Warning.Reference);
        Assert.Equal(Failure.Conflict, (await Assert.ThrowsAsync<ModuleException>(() => Acknowledge(inputs[0]))).Failure);
        Assert.False((await Acknowledge(inputs[1])).Created);

        var update = await requests.Request(tenant, company, shift.Sheet.Id,
            new(Guid.NewGuid(), 0, "2027-01-04T23:00:00.0000002Z", "Test"), ct);
        await reviews.Decide(tenant, company, update.Receipt.Id, new(Guid.NewGuid(), true), ct);
        var corrected = await Read(tuesday);
        Assert.Equal("2", corrected.View.TotalsTicks.Work);
        Assert.All(corrected.Warnings, w => Assert.Equal(new WarningShift(rest.Current.Key, 1, update.Receipt.Id), w.Current));
        Assert.NotEqual(changed.Warnings[0], corrected.Warnings[0]);
        Assert.Equal(maximum.Warning.Actual.Ticks + 1, corrected.Warnings[1].Warning.Actual.Ticks);
        Assert.All((await Queue()).Items, item => Assert.False(item.Warning.Acknowledged));
        Assert.Equal(Failure.Conflict, (await Assert.ThrowsAsync<ModuleException>(() => Acknowledge(inputs[1]))).Failure);
        await directory.ReviseAssignment(tenant, company, person.Id, early.Id,
            new(1, early.Details with { ModelRevision = third.Revision }), ct);
        var reassigned = await Read(tuesday);
        Assert.Equal(corrected.View.Model, reassigned.View.Model);
        Assert.Equal(corrected.Warnings[1].Warning, reassigned.Warnings[1].Warning);
        Assert.NotEqual(corrected.Warnings[1], reassigned.Warnings[1]);
        Assert.Equal(new WarningModel(early.Id, 2, third.Id, 3), reassigned.Warnings[1].Models[0]);
        Assert.Equal(reassigned.Warnings, (await Read(monday)).Warnings);
        Assert.Equal(Failure.NotFound, (await Assert.ThrowsAsync<ModuleException>(() =>
            days.EvaluateWithBasis(tenant, Guid.NewGuid(), tuesday, ct))).Failure);
        await directory.RevokeAssignment(tenant, company, person.Id, early.Id, new(2), ct);
        Assert.Empty((await Read(tuesday)).Warnings);

        var autumn = new DateOnly(2027, 10, 31);
        var fourth = await directory.ReviseModel(tenant, company, first.Id,
            new(3, third.Details with { MaximumShiftMinutes = 60 }), ct);
        var link = await directory.AssignModel(tenant, company, person.Id, new(fourth.Id, 4, autumn, null), ct);
        const string summerTime = "2027-10-31T02:30:00+02:00";
        const string winterTime = "2027-10-31T02:30:00.0000001+01:00";
        await sheets.Record(tenant, company, new(Guid.NewGuid(), summerTime, winterTime,
            [new("Work", summerTime, winterTime)]), ct);
        var warning = Assert.Single((await Read(autumn)).Warnings);
        Assert.Equal(new WarningModel(link.Id, 1, fourth.Id, 4), Assert.Single(warning.Models));
        Assert.Equal(TimeSpan.FromHours(1).Ticks + 1, warning.Warning.Actual.Ticks);
        Assert.Equal(TimeSpan.FromHours(1).Ticks, warning.Warning.Limit.Ticks);
        Assert.Null(warning.Previous);
        var autumnWarning = Assert.Single((await warnings.Read(tenant, company, autumn, null, ct)).Items);
        Assert.True((await warnings.Acknowledge(tenant, company, autumn,
            new(Guid.NewGuid(), autumnWarning.Subject, autumnWarning.Warning.Reference), ct)).Created);
        Assert.True(Assert.Single((await Read(autumn)).View.Shifts.Single().Warnings).Acknowledged);

        // A page with no matches is possible. Paging through 21 eligible people must still
        // return the single real warning exactly once, never empty records or account names.
        var extra = Enumerable.Range(0, 20).Select(_ => Member().Actor).ToArray();
        var larger = organization with { Members = [.. organization.Members, .. extra] };
        var people = new EmployeeDirectory(hr, editor, larger);
        for (var i = 0; i < extra.Length; ++i)
            await people.Register(tenant, company, new($"F-{i:D2}",
                new("Test", "Montage", larger.Branch, null, true, extra[i].MembershipId, true)), ct);
        var queue = new WorkWarnings(db, new OwnTimesheets(db, editor, people), people,
            new Accounts(larger.Members), TimeProvider.System);
        var page = await queue.Read(tenant, company, autumn, null, ct);
        Assert.NotNull(page.Next);
        var more = await queue.Read(tenant, company, autumn, page.Next, ct);
        Assert.Null(more.Next);
        Assert.Equal(autumnWarning with { Warning = autumnWarning.Warning with { Acknowledged = true } },
            Assert.Single(page.Items.Concat(more.Items)));
    }
}
