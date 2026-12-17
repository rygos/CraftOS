using CraftOS.Catalog;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class AssemblyRuleTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("1.23456")]
    [InlineData("-1")]
    [InlineData("12:30")]
    [InlineData(null)]
    public void DurationsArePositivePersonMinutes(string? input) =>
        Assert.Throws<ModuleException>(() => AssemblyRules.Minutes(input));

    [Fact]
    public void WeightedTimeUsesTotalWorkAndTotalProduction()
    {
        var tenant = Guid.NewGuid();
        var id = Guid.NewGuid();
        var observations = new TimeSample[] { new(tenant, id, 1, 2m, 30m), new(tenant, id, 2, 8m, 90m) };
        Assert.Equal(12m, AssemblyRules.Average(observations));
        Assert.Throws<ModuleException>(() => AssemblyRules.Average([]));
    }

    private static (Guid Start, AssemblyGraph Graph) Chain(int depth, int repeats = 1)
    {
        var tenant = Guid.NewGuid();
        var id = Guid.NewGuid();
        var last = new AssemblyRow(Guid.NewGuid(), id, "S", "Montieren", "service", "STK", 1, null);
        var graph = new AssemblyGraph([], []);
        graph.Nodes.Add(id, new AssemblyNode(last, [], [new TimeSample(tenant, id, 1, 3m, 1m)]));
        for (var index = 1; index < depth; index++)
        {
            var next = Guid.NewGuid();
            var head = new AssemblyRow(Guid.NewGuid(), next, "P" + index, "Paket", "package", "STK", 1, null);
            var parts = Enumerable.Range(1, repeats).Select(n => new AssemblyPart(tenant, next, n, 1m, null, null, id)).ToArray();
            graph.Nodes.Add(next, new AssemblyNode(head, parts, []));
            id = next;
        }
        return (id, graph);
    }

    [Fact]
    public void SharedBranchesAccumulateBeforeRounding()
    {
        var (id, graph) = Chain(2, 3);
        var result = AssemblyRules.Expand(graph, id, 2m);
        Assert.Equal("2", result.TotalMinutes);
        var service = Assert.Single(result.Services);
        Assert.Equal("6", service.Quantity);
        Assert.Equal("0.333333333333", service.MinutesPerUnit);
    }

    [Theory]
    [InlineData(13, 1)]
    [InlineData(5, 10)]
    public void ExpansionsHaveDepthAndWorkLimits(int depth, int repeats)
    {
        var (id, graph) = Chain(depth, repeats);
        Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() => AssemblyRules.Expand(graph, id, 1m)).Failure);
    }

    [Fact]
    public void DeepestAllowedPathResolvesButUnrepresentableQuantitiesFail()
    {
        var (id, graph) = Chain(AssemblyRules.DepthLimit);
        Assert.Equal("1", AssemblyRules.Expand(graph, id, 3m).TotalMinutes);
        Assert.Throws<ModuleException>(() => AssemblyRules.Expand(graph, id, 0.0000001m));
    }
}
