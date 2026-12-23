using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.HumanResources;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Projects;
using CraftOS.Projects.Contracts.V1;
using Xunit;
using static CraftOS.HumanResources.EmployeeDirectory;

namespace CraftOS.Host.Tests;

public sealed class AssignedOrdersTests
{
    private readonly WorkState state = new();
    private readonly Guid user = Guid.NewGuid();
    private readonly Guid membership = Guid.NewGuid();
    private readonly Guid other = Guid.NewGuid();
    private readonly HashSet<Guid> active = [];

    private void Apply(WorkEvent change) =>
        state.Apply(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), state.Revision + 1,
            other, DateTime.UtcNow, "task", JsonSerializer.Serialize(change)));

    private WorkTask Add(Guid responsible, string number = "AU-1")
    {
        var leader = new ProjectPerson(user, "Project lead");
        var order = new ProjectOrder(Guid.NewGuid(), number, "Order details", leader);
        var site = new AssignedSite(Guid.NewGuid(), "S", "Site details", 1, []);
        active.Add(site.Id);
        var day = new DateOnly(2031, 4, 17);
        var package = new ProjectPackage(Guid.NewGuid(), "Package details", order.Id, site.Id,
            "Trade", leader, day, day, false);
        var task = new WorkTask(Guid.CreateVersion7(), Guid.NewGuid(), package.Id, "task", "Task details",
            new(responsible, "Contact details"), day, 1, [], [], false);
        Apply(new(Order: order, Site: site, Package: package, Task: task));
        return task;
    }

    private AssignedOrderPage Page(AssignedOrderCursor? after = null) =>
        OrderRegister.AssignedPage(state, active, user, membership, after);

    [Fact]
    public void OnlyIndividualOpenTasksCountEvenForTheOrderAndPackageLeader()
    {
        var first = Add(user);
        var second = Add(user, "AU-2");
        Add(other, "AU-3");
        Apply(new(Task: Add(user) with { Done = true }));
        Apply(new(Task: Add(user) with { Kind = "milestone" }));
        Apply(new(Task: Add(user) with { Kind = "checklist" }));
        var page = Page();
        Assert.Equal(state.Revision, page.Revision);
        Assert.Equal(new[] { first.Id, second.Id }.Order(), page.Items.Select(i => i.TaskId));
        Assert.Equal(new[] { "AU-1", "AU-2" }, page.Items.Select(i => i.OrderNumber).Order());
        Assert.DoesNotContain("details", JsonSerializer.Serialize(page), StringComparison.OrdinalIgnoreCase);
        Apply(new(Task: first with { Responsible = new(other, "New") }));
        Assert.Equal(second.Id, Assert.Single(Page().Items).TaskId);
        Apply(new(Closure: new(1, 1, other, DateTime.UtcNow, "Closed", new([], []))));
        Assert.Empty(Page().Items);
        Assert.Null(Page().Revision);
    }

    [Fact]
    public void SiteRequiresBothCurrentMembershipAndAccountAndAnActiveProperty()
    {
        var task = Add(user);
        var site = state.Sites[state.Packages[task.PackageId].SiteId];
        void Restrict(Guid account, Guid member) =>
            Apply(new(Site: site with { Readers = [new(new(account, "Reader"), member)] }));
        Restrict(user, other);
        Assert.Empty(Page().Items);
        Restrict(other, membership);
        Assert.Empty(Page().Items);
        Restrict(user, membership);
        Assert.Equal(site.Id, Assert.Single(Page().Items).SiteId);
        active.Clear();
        Assert.Empty(Page().Items);
    }

    [Fact]
    public void MissingClosedOrUnboundPackageNeverSuppliesAnOrder()
    {
        var task = Add(user);
        var package = state.Packages[task.PackageId];
        Apply(new(Package: package with { Done = true }));
        Assert.Empty(Page().Items);
        Apply(new(Package: package with { OrderId = null }));
        Assert.Empty(Page().Items);
        Apply(new(Package: package with { OrderId = Guid.NewGuid() }));
        Assert.Empty(Page().Items);
        state.Packages.Clear();
        Assert.Empty(Page().Items);
    }

    [Fact]
    public void PageBoundaryUsesVisibleTaskIdsAndCurrentRevision()
    {
        var hidden = Add(other);
        var tasks = Enumerable.Range(0, 26).Select(i => Add(user, $"AU-{i}").Id).Order().ToArray();
        var page = Page();
        Assert.Equal(tasks[..25], page.Items.Select(t => t.TaskId));
        Assert.Equal(new AssignedOrderCursor(state.Revision, tasks[24]), page.Next);
        var last = Page(page.Next);
        Assert.Null(last.Next);
        Assert.Equal(tasks[25], Assert.Single(last.Items).TaskId);
        Assert.Equal(CustomerError.NotFound,
            Assert.Throws<CustomerException>(() => Page(new(state.Revision, hidden.Id))).Error);
        Assert.Equal(CustomerError.Invalid,
            Assert.Throws<CustomerException>(() => Page(new(state.Revision, Guid.Empty))).Error);
        Add(user);
        Assert.Equal(CustomerError.Conflict, Assert.Throws<CustomerException>(() => Page(page.Next)).Error);
    }

    [Fact]
    public void WorkplaceRequiresExactlyOneActiveMatchAndConsistentBranch()
    {
        var branch = Guid.NewGuid();
        var team = Guid.NewGuid();
        var workplace = new Workplace([new(branch, "A", "First")], [new(team, "T", branch)], []);
        var current = new PersonalWorkplace(branch, team);
        Assert.True(ValidWorkplace([current], workplace));
        Assert.True(ValidWorkplace([new(branch, null)], workplace));
        Assert.False(ValidWorkplace([], workplace));
        Assert.False(ValidWorkplace([current, current], workplace));
        Assert.False(ValidWorkplace([new(null, null)], workplace));
        Assert.False(ValidWorkplace([new(other, null)], workplace));
        Assert.False(ValidWorkplace([new(branch, other)], workplace));
        Assert.False(ValidWorkplace([current], workplace with { Teams = [new(team, "T", other)] }));
    }
}
