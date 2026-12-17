using CraftOS.CRM;
using CraftOS.CRM.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class SalesRuleTests
{
    private static readonly DateOnly Due = new(2026, 3, 10);

    [Theory]
    [InlineData("-1")]
    [InlineData(" 2.00")]
    [InlineData("2,00")]
    [InlineData("1.23456")]
    [InlineData("1e3")]
    [InlineData("100000000000000")]
    [InlineData("2.")]
    [InlineData("")]
    public void AmountIsAnExactNonNegativeDecimal(string value) =>
        Assert.Throws<CustomerException>(() => SalesRules.Price(value));

    [Fact]
    public void TheFullPriceRangeFitsTheStorageFormat()
    {
        Assert.Equal(0m, SalesRules.Price("0.0000"));
        Assert.Equal(99_999_999_999_999.9999m, SalesRules.Price("99999999999999.9999"));
        var rate = new NewRate("art", "eur", "0.0001", 10000, Due, null);
        var tenant = Guid.NewGuid();
        var group = Guid.NewGuid();
        Assert.Equal("EUR", SalesRules.Rate(tenant, null, group, rate).Currency);
        Assert.Throws<CustomerException>(() => SalesRules.Rate(tenant, Guid.NewGuid(), group, rate));
        Assert.Throws<CustomerException>(() => SalesRules.Rate(tenant, null, null, rate));
        Assert.Throws<CustomerException>(() => SalesRules.Rate(tenant, null, group, rate with { Until = Due }));
    }

    [Theory]
    [InlineData("new", "proposal")]
    [InlineData("new", "won")]
    [InlineData("qualified", "new")]
    [InlineData("qualified", "won")]
    [InlineData("proposal", "qualified")]
    [InlineData("lost", "new")]
    [InlineData("won", "lost")]
    public void TransitionsCannotSkipOrReopen(string current, string stage)
    {
        var lead = new Opportunity(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Ausbau", current, null, Due, 1);
        var input = new MoveLead(1, stage, null, stage is "won" or "lost" ? null : Due.AddDays(1));
        Assert.Throws<CustomerException>(() => SalesRules.Advance(lead, input));
        Assert.Equal(1, lead.Revision);
    }

    [Fact]
    public void QualificationCanOnlyBeRecordedOnEntry()
    {
        var lead = new Opportunity(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Ausbau", "new", null, Due, 1);
        var input = new MoveLead(1, "qualified", " Termin vereinbart ", Due.AddDays(2));
        var next = SalesRules.Advance(lead, input);
        Assert.Equal("Termin vereinbart", next.Qualification);
        Assert.Equal(2, next.Revision);
        Assert.Throws<CustomerException>(() => SalesRules.Advance(next, input with { Revision = 2, Stage = "proposal" }));
        Assert.Equal("lost", SalesRules.Advance(next, new(2, "lost", null, null)).Stage);
    }

    [Fact]
    public async Task DisabledOrUnapprovedRequestsNeverReachTheAdapter()
    {
        var adapter = new Recorder();
        var policy = CreditRules.Configure(Guid.NewGuid(), null,
            new(0, true, "synthetic-v1", "REVIEW-1", "BASIS-1", "test", 1), true);
        var request = new CheckRequest("DEMO-OK", 1);
        foreach (var invalid in new CreditPermission?[]
        {
            null, policy with { Enabled = false }, policy with { Approval = "" }, policy with { Basis = "" },
            policy with { RetentionDays = 31 }, policy with { Purpose = "other" }, policy with { Provider = "unknown" }
        })
            await Assert.ThrowsAsync<CustomerException>(() => CreditRules.Send(adapter, invalid, request, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<CustomerException>(() => CreditRules.Send(adapter, policy, new("NAME", 1), TestContext.Current.CancellationToken));
        adapter.Available = false;
        await Assert.ThrowsAsync<CustomerException>(() => CreditRules.Send(adapter, policy, request, TestContext.Current.CancellationToken));
        Assert.Empty(adapter.Received);
        adapter.Available = true;
        await CreditRules.Send(adapter, policy, request, TestContext.Current.CancellationToken);
        var sample = Assert.Single(adapter.Received);
        Assert.Equal("DEMO-OK", sample.Reference);
        Assert.Equal(nameof(TestQuery.Reference), Assert.Single(typeof(TestQuery).GetProperties()).Name);
    }

    private sealed class Recorder : ICreditAdapter
    {
        public bool Available { get; set; } = true;
        internal List<TestQuery> Received { get; } = [];

        public Task<CheckReceipt> Send(TestQuery query, CancellationToken ct)
        {
            Received.Add(query);
            return Task.FromResult(new CheckReceipt("test-received", ["reference"]));
        }
    }
}
