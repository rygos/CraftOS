using CraftOS.Context;
using CraftOS.Documents;
using CraftOS.Documents.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class RecognitionTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(100, 10)]
    public void LimitsAllowUncertainRecognition(int score, int pages) =>
        DocumentService.ValidateRecognition(new("recognized", "Öffnung\nWest", score, pages, "tesseract 5.5"));

    [Theory]
    [InlineData("", 92, 1)]
    [InlineData(" \t ", 91, 1)]
    [InlineData("A\0B", 50, 1)]
    [InlineData("Halle", -1, 1)]
    [InlineData("Halle", 101, 2)]
    [InlineData("Halle", 43, 0)]
    [InlineData("Halle", 10, 11)]
    public void RejectsUnusableResults(string text, int score, int pages) =>
        Assert.Equal(Failure.Unavailable, Assert.Throws<ModuleException>(() =>
            DocumentService.ValidateRecognition(new("recognized", text, score, pages, "tesseract 5.5"))).Failure);

    [Fact]
    public void BindsLimitToUtf8AndSeparatesFailures()
    {
        var complete = new ProcessedDocument("recognized", new string('ä', 65536), 73, 1, "tesseract 5.5");
        DocumentService.ValidateRecognition(complete);
        foreach (var bad in new[] { complete with { Text = complete.Text + "!" }, complete with { Engine = "other" },
                     complete with { State = "valid" }, complete with { Engine = null } })
            Assert.Equal(Failure.Unavailable,
                Assert.Throws<ModuleException>(() => DocumentService.ValidateRecognition(bad)).Failure);
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() =>
            DocumentService.ValidateRecognition(new("rejected"))).Failure);
    }
}
