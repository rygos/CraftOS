using CraftOS.Context;
using CraftOS.Integrations;
using CraftOS.Purchasing;
using CraftOS.Purchasing.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class IdsBasketTests
{
    private const string Item = """
        <OrderItem><ArtNo>IDS-15</ArtNo><Qty>5.50</Qty><QU>MTR</QU>
        <Kurztext>Kupferrohr</Kurztext><NetPrice>87.45</NetPrice><PriceBasis>25</PriceBasis></OrderItem>
        """;

    private static string Document(string items) => $"""
        <Warenkorb xmlns="http://www.itek.de/Shop-Anbindung/Warenkorb/">
        <WarenkorbInfo><Date>2026-12-18</Date><Time>11:12:13</Time>
        <RueckgabeKZ>Warenkorbrückgabe</RueckgabeKZ><Version>2.5</Version></WarenkorbInfo>
        <Order><OrderInfo><ModeOfShipment>Lieferung</ModeOfShipment><Cur>EUR</Cur></OrderInfo><SupplierInfo><IDNo>NW</IDNo></SupplierInfo>
        {items}</Order></Warenkorb>
        """;

    [Fact]
    public void MapsShopReferencesAndAllowsMissingPricesWithoutGuessing()
    {
        var file = IdsXml.Read(Document(Item + """
            <OrderItem><ArtNo>0012</ArtNo><Qty>2</Qty><QU>PCE</QU><OfferPrice>9</OfferPrice>
            <Hinweis>Auf Anfrage</Hinweis></OrderItem>
            """));
        Assert.NotNull(file);
        Assert.Equal("NW", file.Supplier);
        Assert.Equal(new DateOnly(2026, 12, 18), file.Issued);
        Assert.Equal(new("IDS-15", "5.5", "MTR", "87.45", "25", "Kupferrohr", null), file.Items[0]);
        Assert.Equal(new("0012", "2", "PCE", null, "1", null, "Auf Anfrage"), file.Items[1]);
    }

    [Theory]
    [InlineData("2.5</Version", "2.4</Version")]
    [InlineData("Warenkorbrückgabe", "Warenkorbrückgabe mit Bestellung")]
    [InlineData("http://www.itek.de", "urn:other")]
    [InlineData("2026-12-18", "2026-02-29")]
    [InlineData("11:12:13", "24:00:00")]
    [InlineData("5.50", "1.001")]
    [InlineData("5.50", "0")]
    [InlineData("5.50", "1e2")]
    [InlineData("5.50", "2,5")]
    [InlineData("87.45", "-1")]
    [InlineData("87.45", "0.00001")]
    [InlineData("87.45", "12345678901")]
    [InlineData("<PriceBasis>25", "<PriceBasis>0")]
    [InlineData("EUR", "USD")]
    [InlineData("<ModeOfShipment>Lieferung</ModeOfShipment>", "")]
    [InlineData("</OrderItem>", "<Zuschlag>0.50</Zuschlag></OrderItem>")]
    [InlineData("</SupplierInfo>", "<IDNo>X</IDNo></SupplierInfo>")]
    [InlineData("<OrderInfo>", "<OrderInfo><OrderConfNo>1</OrderConfNo>")]
    [InlineData("<OrderItem>", "<OrderItem><ItemChara>extra</ItemChara>")]
    [InlineData("</OrderItem>", "<Fehlercode>4</Fehlercode></OrderItem>")]
    [InlineData("<Qty>", "<Qty>1</Qty><Qty>")]
    [InlineData("<ArtNo>", "<ArtNo mode='x'>")]
    [InlineData("<Order>", "<Order><Company>wrong</Company>")]
    [InlineData("<Warenkorb ", "<!DOCTYPE Warenkorb><Warenkorb ")]
    public void RejectsUnsupportedOrAmbiguousReturns(string from, string to) =>
        Assert.Null(IdsXml.Read(Document(Item).Replace(from, to)));

    [Fact]
    public void EnforcesLineAndDocumentLimits()
    {
        Assert.Null(IdsXml.Read(Document("")));
        Assert.Equal(100, IdsXml.Read(Document(string.Concat(Enumerable.Repeat(Item, 100))))?.Items.Length);
        Assert.Null(IdsXml.Read(Document(string.Concat(Enumerable.Repeat(Item, 101)))));
        Assert.Null(IdsXml.Read(Document(Item).PadRight(131073)));
    }

    [Fact]
    public void UsesOriginalPriceBasisForFinalRounding()
    {
        Assert.Equal("3.498", CartRules.UnitNet("87.45", "25"));
        Assert.Equal("19.24", CartRules.Net("5.5", "87.45", "25"));
        Assert.Equal("0.01", CartRules.Net("0.03", "1", "6"));
        Assert.Equal("1.00", CartRules.Net("3", "1", "3"));
        Assert.Throws<ModuleException>(() => CartRules.Net("1", "0.0001", "99"));
        Assert.Throws<ModuleException>(() => CartRules.Net("999999999", "9999999999", "0.01"));
    }

    private sealed class Timer : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 18, 12, 34, 56, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly ShopOwner Owner = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private static readonly PurchaseParty Supplier = new(Guid.NewGuid(), "NW", "Nordwerk", 1);
    private static readonly Uri Shop = new("https://shop.example.invalid/ids");
    private const string Craft = "https://craft.example.invalid";
    private const string Origin = "https://shop.example.invalid";
    private static ShopReturn Basket(PurchaseParty _) =>
        new(new(2026, 12, 18), [new(Guid.NewGuid(), 1, "IDS-15", "2", "PCE", "3", "1", null, null)]);

    [Fact]
    public void BindsOwnerShopRevisionAndTime()
    {
        var clock = new Timer();
        var store = new CartSessions(clock);
        var flow = store.Open(Owner, Supplier, Craft, Shop);
        var token = flow.HookUrl.Split('/').Last();
        Assert.Equal(64, token.Length);
        foreach (var other in new[] { Owner with { Tenant = Guid.NewGuid() }, Owner with { Company = Guid.NewGuid() },
            Owner with { User = Guid.NewGuid() }, Owner with { Login = Guid.NewGuid() },
            Owner with { Membership = Guid.NewGuid() } })
            Assert.Throws<ModuleException>(() => store.Read(other, flow.Id));
        Assert.Throws<ModuleException>(() => store.Receive(token, Craft, Basket));
        Assert.False(store.Receive(token, Origin, Basket));
        Assert.Throws<ModuleException>(() => store.Receive(token, Origin, Basket));
        Assert.True(store.Open(Owner, Supplier, Craft, Shop).Returned);
        var updated = store.Open(Owner, Supplier with { Revision = 2 }, Craft, Shop);
        Assert.NotEqual(flow.Id, updated.Id);
        Assert.Throws<ModuleException>(() => store.Read(Owner, flow.Id));
        clock.Now = updated.Expires;
        Assert.Throws<ModuleException>(() => store.Read(Owner, updated.Id));
        Assert.Throws<ModuleException>(() => store.Receive(updated.HookUrl.Split('/').Last(), Origin, Basket));
    }

    [Fact]
    public async Task AdoptionRejectsConcurrentChangesAndRetriesOnlyIdenticalReceipts()
    {
        var store = new CartSessions(new Timer());
        var flow = store.Open(Owner, Supplier, Craft, Shop);
        var id = flow.Id;
        store.Receive(flow.HookUrl.Split('/').Last(), Origin, Basket);
        var input = new TakeCart(Supplier.Id, "first", "NORD", new(2026, 12, 31), true);
        Task<Guid[]> Unexpected(PurchaseParty p, ShopReturn b) => throw new InvalidOperationException();
        await Assert.ThrowsAsync<ModuleException>(() => store.Take(Owner, id, input, Unexpected));
        store.Reviewed(Owner, id, input.Digest);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.Take(Owner, id, input, Unexpected));
        var pending = new TaskCompletionSource<Guid[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var saving = store.Take(Owner, id, input, (_, _) => pending.Task);
        Assert.Throws<ModuleException>(() => store.Cancel(Owner, id));
        await Assert.ThrowsAsync<ModuleException>(() => store.Take(Owner, id, input, Unexpected));
        pending.SetResult([Guid.NewGuid()]);
        var saved = await saving;
        Assert.Equal(saved, await store.Take(Owner, id, input, Unexpected));
        await Assert.ThrowsAsync<ModuleException>(() => store.Take(Owner, id, input with { Warehouse = "SÜD" }, Unexpected));
        Assert.Equal(saved, store.Read(Owner, id).DemandIds);
    }
}
