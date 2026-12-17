using CraftOS.Context;
using CraftOS.Sales;
using CraftOS.Sales.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class QuoteHistoryTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 11, 0, 0, DateTimeKind.Utc);
    private static QuoteView Sample()
    {
        QuoteItem Item(string name, bool chosen, decimal price, string kind = "alternative") =>
            QuoteRules.Line(new(kind, kind == "alternative" ? "A" : null, chosen, name, null,
                "1", "SET", "1", null, null, "Paket", null), name, "SET", 1, price, null);
        var basic = QuoteRules.Variant("Standard", null, [Item("Arbeit", true, 80, "fixed"),
            Item("Regler", true, 50), Item("Regler XT", false, 75)]);
        var extra = QuoteRules.Variant("Komfort", null, [Item("Ausstattung", true, 221, "fixed")]);
        var layout = new QuoteLayout(Guid.NewGuid(), 1, "Nord", "teal", null, "Firma", "Kiel", "Kunde", "Test", "Anrede");
        return new(Guid.NewGuid(), 4, Guid.NewGuid(), new(Guid.NewGuid(), 2, "K-1", "Kunde", []),
            new(2026, 12, 10), new(2026, 12, 30), "EUR", layout, null, [basic, extra], Guid.NewGuid(), Now.AddDays(-1));
    }

    private static ReviseQuote Change(QuoteView source, params QuoteAdjustment[] rows) =>
        new(Guid.NewGuid(), source.CompanyId, source.Revision, "Wunsch des Kunden",
            source.ValidUntil, rows, null);

    [Fact]
    public void RepricesFromSourceWithoutReplacingIdsOrEditingTheOriginal()
    {
        var before = Sample();
        var rows = before.Variants[0].Items;
        var actor = Guid.NewGuid();
        var next = QuoteRevisions.Apply(before, Change(before, new(rows[0].Id, true, "2", "80.0025"),
            new(rows[1].Id, false, null, null), new(rows[2].Id, true, null, null)), actor, Now);
        Assert.Equal(before.Id, next.Id);
        Assert.Equal(5, next.Revision);
        Assert.Equal(actor, next.ActorId);
        Assert.Equal(Now, next.OccurredAt);
        Assert.Equal(before.Variants.Select(v => v.Id), next.Variants.Select(v => v.Id));
        Assert.Equal(rows.Select(i => i.Id), next.Variants[0].Items.Select(i => i.Id));
        Assert.Same(before.Customer, next.Customer);
        Assert.Equal("235.01", next.Variants[0].Net);
        Assert.Equal("235.01", next.Variants[0].Packages[0].Net);
        Assert.Equal("221.00", next.Variants[1].Net);
        Assert.Equal("130.00", before.Variants[0].Net);
        Assert.Equal("80", rows[0].UnitNet);
        Assert.True(rows[1].Selected);
    }

    [Fact]
    public void ExpiryChangeCanKeepAllHistoricInputs()
    {
        var before = Sample();
        var change = Change(before) with { ValidUntil = before.ValidUntil.AddDays(10) };
        var after = QuoteRevisions.Apply(before, change, before.ActorId, Now);
        Assert.Equal(change.ValidUntil, after.ValidUntil);
        Assert.Same(before.German, after.German);
        Assert.Equal("130.00", after.Variants[0].Net);
    }

    [Fact]
    public void RequiresChangeReasonUniqueTargetsAndValidSelection()
    {
        var before = Sample();
        var row = before.Variants[0].Items[0];
        var update = new QuoteAdjustment(row.Id, true, "2", "22");
        var change = Change(before, update);
        foreach (var invalid in new[]
        {
            Change(before), change with { RequestId = Guid.Empty }, change with { Reason = " " },
            change with { Reason = "x\ny" }, change with { Reason = new string('A', 241) },
            change with { Changes = null }, change with { Changes = [null!] },
            change with { BaseRevision = 3 }, change with { CompanyId = Guid.NewGuid() },
            change with { ValidUntil = before.Issued.AddDays(-1) },
            Change(before, update, update), Change(before, update with { ItemId = Guid.NewGuid() }),
            Change(before, update with { Selected = false }),
            Change(before, update with { ItemId = before.Variants[0].Items[2].Id }),
            Change(before, update with { UnitNet = "80.0000", Quantity = "1" })
        }) Assert.Throws<ModuleException>(() => QuoteRevisions.Apply(before, invalid, before.ActorId, Now));
    }

    [Theory]
    [InlineData("-5", "1")]
    [InlineData("1", "0")]
    [InlineData("1.2345678", "25")]
    [InlineData("1", "0.001")]
    [InlineData("99999999", "99999999")]
    [InlineData("1", "1.23456")]
    public void InvalidAmountsCannotBeSaved(string quantity, string unitNet)
    {
        var before = Sample();
        var row = before.Variants[0].Items[0];
        var change = Change(before, new QuoteAdjustment(row.Id, true, quantity, unitNet));
        Assert.Throws<ModuleException>(() => QuoteRevisions.Apply(before, change, before.ActorId, Now));
    }

    [Fact]
    public void FrozenEstimateAndResolvedAssemblyCannotAcquireInconsistentQuantities()
    {
        var before = Sample();
        var lines = before.Variants[0].Items;
        lines[0] = lines[0] with { EstimateId = Guid.NewGuid() };
        lines[1] = lines[1] with { Assembly = new(Guid.NewGuid(), Guid.NewGuid(), 1, "M1", "kit", []) };
        foreach (var adjustment in new QuoteAdjustment[]
        {
            new(lines[0].Id, true, null, "1"), new(lines[0].Id, true, "2", null),
            new(lines[1].Id, true, "2", null)
        })
            Assert.Throws<ModuleException>(() => QuoteRevisions.Apply(before, Change(before, adjustment), before.ActorId, Now));
        var input = Change(before, new QuoteAdjustment(lines[1].Id, true, null, "60"));
        Assert.Equal("140.00", QuoteRevisions.Apply(before, input, before.ActorId, Now).Variants[0].Net);
    }
}
