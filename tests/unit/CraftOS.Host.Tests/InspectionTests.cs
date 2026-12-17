using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects;
using CraftOS.Projects.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class InspectionTests
{
    private static readonly Guid Actor = Guid.NewGuid(), Id = Guid.NewGuid(), Package = Guid.NewGuid();
    private static readonly DateOnly Accepted = new(2026, 6, 3);
    private static readonly DateTime Now = new(2026, 6, 4, 8, 0, 0, DateTimeKind.Utc);
    private static HandoverInput Input() =>
        new("partial", Accepted, [Package], "Geländer", null, "Max Test", null, true);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("0123-456")]
    [InlineData("M\u200bax")]
    [InlineData("M\u2028ax")]
    [InlineData("E\u2029va")]
    [InlineData("M\tTest")]
    public void EmptyAndInvisibleNamesAreNotValidConfirmations(string? name) =>
        Assert.Throws<CustomerException>(() => OrderRegister.CheckSignatory(Input() with { SignedName = name }));

    [Fact]
    public void TheOptionalDrawingIsBoundedAndNeverReplacesConsent()
    {
        HandoverPoint[] segment = [new(0, 0), new(640, 200)];
        var example = Input();
        OrderRegister.CheckSignatory(example);
        OrderRegister.CheckSignatory(example with { Ink = [segment] });
        Assert.Throws<CustomerException>(() => OrderRegister.CheckSignatory(example with { Confirmed = false, Ink = [segment] }));
        HandoverPoint[][][] invalid =
        [
            [], [null!], [[]], [[segment[0]]], [[segment[0], segment[0]]], [[segment[0], null!]],
            [[segment[0], new(641, 10)]], [[new(2, -1), segment[0]]], Enumerable.Repeat(segment, 33).ToArray(),
            [Enumerable.Repeat(segment, 801).SelectMany(s => s).ToArray()]
        ];
        foreach (var strokes in invalid)
            Assert.Throws<CustomerException>(() => OrderRegister.CheckSignatory(example with { Ink = strokes }));
    }

    private static InspectionHistory AcceptedPart()
    {
        var history = new InspectionHistory();
        var protocol = new Handover(Id, "partial", Accepted, "Treppenlauf", null,
            [new(Package, "Handlauf", "Holz", Guid.NewGuid(), "Halle", Id, Accepted)], Actor, Now);
        history.Handovers.Add(Id, protocol);
        return history;
    }

    [Fact]
    public void OnlyAnExplicitAgreementMayDepartFromTheOriginalAcceptanceDate()
    {
        var history = AcceptedPart();
        var term = new WarrantyInput(Id, Package, "acceptance", "Anhang 3", Accepted.AddDays(1),
            Accepted.AddYears(2), "Geprüft");
        Assert.Throws<CustomerException>(() => OrderRegister.Warranty(history, term, Actor, Now));
        Assert.Throws<CustomerException>(() => OrderRegister.Warranty(history, term with { Basis = "unknown" }, Actor, Now));
        var valid = OrderRegister.Warranty(history, term with { Basis = "agreement" }, Actor, Now);
        Assert.Equal(Accepted.AddDays(1), valid.Start);
        Assert.Equal(Accepted, history.First(Package)!.OriginalDate);
    }

    [Fact]
    public void AReviewOnlySuspendsTheExistingWindowAndRequiresNewEvidenceToRestoreIt()
    {
        var history = AcceptedPart();
        var term = new WarrantyInput(Id, Package, "acceptance", "Anhang 3", Accepted, Accepted.AddYears(2), "Geprüft");
        var review = term with { Basis = "review", Reason = "Termin klären", Start = null, End = null };
        Assert.Throws<CustomerException>(() => OrderRegister.Warranty(history, review, Actor, Now));
        history.Warranties.Add(OrderRegister.Warranty(history, term, Actor, Now));
        Assert.Throws<CustomerException>(() => OrderRegister.Warranty(history, term with { Basis = "review" }, Actor, Now));
        history.Warranties.Add(OrderRegister.Warranty(history, review, Actor, Now));
        Assert.Throws<CustomerException>(() => OrderRegister.Warranty(history, review, Actor, Now));
        Assert.Throws<CustomerException>(() => OrderRegister.Warranty(history, term with { Reference = "" }, Actor, Now));
        Assert.Null(history.Warranties[^1].End);
        Assert.Equal(term.End, history.Warranties[0].End);
    }

    [Fact]
    public void OnlyInspectionEventsCanFollowTheFixedProjectReport()
    {
        var file = new WorkState();
        var report = new ProjectClosure(1, 0, Actor, Now, "Schluss", new([], []));
        var row = new ProjectRevision(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, Actor, Now,
            "close", JsonSerializer.Serialize(new WorkEvent(Closure: report)));
        file.Apply(row);
        var original = file.Closure;
        var request = new InspectionEntry(Guid.NewGuid(), "A", Warranty: new(Id, Package, "agreement", "Anhang 3",
            Accepted, Accepted.AddYears(2), "Geprüft", Actor, Now));
        file.Apply(row with { Revision = 2, Kind = "warranty", Content = JsonSerializer.Serialize(request) });
        Assert.Same(original, file.Closure);
        Assert.True(file.Inspections.Replayed(Actor, request.RequestId, "A"));
        Assert.False(file.Inspections.Replayed(Guid.NewGuid(), request.RequestId, "A"));
        Assert.Throws<CustomerException>(() => file.Inspections.Replayed(Actor, request.RequestId, "B"));
        Assert.Throws<CustomerException>(() => file.Apply(row with { Revision = 3, Kind = "package" }));
        Assert.Equal(2, file.Revision);
    }
}
