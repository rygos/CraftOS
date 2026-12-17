using System.Text;
using CraftOS.Documents;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class SearchSegmentTests
{
    [Fact]
    public void StoredTextIsLosslessEvenAtASurrogatePair()
    {
        var tenant = Guid.NewGuid();
        var version = Guid.NewGuid();
        var text = new string('ü', 32767) + "\U0001F527" + new string('ä', 80000) + " Ziel";
        var parts = SearchSegment.Split(tenant, version, "digest", Encoding.UTF8.GetBytes(text)).ToArray();
        Assert.Equal(32767, parts[0].Content.Length);
        Assert.Equal(text, string.Concat(parts.Select(p => p.Content)));
        Assert.All(parts, p =>
        {
            Assert.Equal(tenant, p.TenantId);
            Assert.Equal(version, p.VersionId);
            Assert.Equal("digest", p.Digest);
            Assert.InRange(new UTF8Encoding(false, true).GetByteCount(p.Content), 1, 131072);
        });
    }

    [Fact]
    public void FullSizeFileKeepsWholeWordsAndContiguousPositions()
    {
        var data = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("Lichtanlage ", 349525)) + "Ende");
        Assert.Equal(4194304, data.Length);
        var parts = SearchSegment.Split(Guid.NewGuid(), Guid.NewGuid(), "digest", data).ToArray();
        Assert.InRange(parts.Length, 2, 256);
        Assert.Equal(Enumerable.Range(0, parts.Length), parts.Select(p => p.Position));
        Assert.All(parts[..^1], p => Assert.EndsWith("Lichtanlage ", p.Content));
        Assert.EndsWith("Ende", parts[^1].Content);
        Assert.Equal(data, Encoding.UTF8.GetBytes(string.Concat(parts.Select(p => p.Content))));
    }
}
