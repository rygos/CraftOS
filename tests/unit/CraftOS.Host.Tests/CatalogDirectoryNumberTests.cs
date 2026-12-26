using System.Text.Json;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Catalog.Migrations;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class CatalogDirectoryNumberTests
{
    [Fact]
    public void RollbackCannotEraseOccupiedDirectoryKeysOrReceipts()
    {
        var migration = new DirectoryNumberLedger();
        Assert.Throws<NotSupportedException>(() => _ = migration.DownOperations);
    }

    [Fact]
    public void PreviousManualRequestsStillHaveNoImplicitConfirmationOrRequestId()
    {
        var manual = JsonSerializer.Deserialize<RegisterEntry>("""{"number":"H-1","name":"Nordwerk"}""",
            JsonSerializerOptions.Web);
        Assert.Equal(new RegisterEntry("H-1", "Nordwerk"), manual);
        var proposed = JsonSerializer.Deserialize<SetDirectorySeries>(
            """{"revision":0,"mode":"automatic","pattern":"A-{NR}","digits":4,"first":42,"reason":"Import"}""",
            JsonSerializerOptions.Web);
        Assert.NotNull(proposed);
        Assert.False(proposed.Confirmed);
        Assert.Null(proposed.ExpectedNext);
    }

    [Theory]
    [InlineData(typeof(RegisterEntry), """{"number":"H-1","actorId":"forged"}""")]
    [InlineData(typeof(NewProduct), """{"number":"A-1","origin":"import"}""")]
    [InlineData(typeof(NewProduct), """{"number":"A-1","sequence":1}""")]
    [InlineData(typeof(ChangeProduct), """{"revision":1,"number":"A-2"}""")]
    [InlineData(typeof(SetDirectorySeries), """{"mode":"automatic","tenantId":"forged"}""")]
    [InlineData(typeof(SetDirectorySeries), """{"mode":"automatic","minimum":1}""")]
    [InlineData(typeof(SetDirectorySeries), """{"mode":"automatic","canChange":true}""")]
    public void ClientsCannotSupplyHistoryAuthorityOrRenameAProduct(Type contract, string request) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize(request, contract, JsonSerializerOptions.Web));

    [Fact]
    public void OnlyNewInternalProductsExtendTheProtectedSupplierReview()
    {
        var directory = new DirectoryItem(Guid.NewGuid(), "I", "Original");
        var review = new FeedReview(new(Guid.NewGuid(), "NW", "Nordwerk", 1), directory, directory, [], []);
        using var previous = JsonDocument.Parse(JsonSerializer.Serialize(review));
        Assert.False(previous.RootElement.TryGetProperty(nameof(review.NumberContinuation), out _));
        var current = review with { NumberContinuation = new("product", 7, 12, 31) };
        var changed = current with { NumberContinuation = new("product", 8, 12, 31) };
        Assert.NotEqual(JsonSerializer.Serialize(current), JsonSerializer.Serialize(changed));
        Assert.Equal(current.NumberContinuation, JsonSerializer.Deserialize<FeedReview>(
            JsonSerializer.Serialize(current, JsonSerializerOptions.Web), JsonSerializerOptions.Web)?.NumberContinuation);
    }
}
