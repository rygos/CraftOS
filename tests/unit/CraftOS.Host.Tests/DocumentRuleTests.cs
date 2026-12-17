using CraftOS.Context;
using Xunit;
using CraftOS.Documents;

namespace CraftOS.Host.Tests;

public sealed class DocumentRuleTests
{
    [Theory]
    [InlineData("ClamAV 1.5.5/12345/Thu Dec 17 10:00:00 2026", true)]
    [InlineData("ClamAV 1.5.5/12345/Thu Dec 10 12:00:00 2026", true)]
    [InlineData("ClamAV 1.5.5/12345/Thu Dec 10 11:59:59 2026", false)]
    [InlineData("ClamAV 1.5.5/12345/Mon Feb  2 08:24:10 2026", false)]
    [InlineData("ClamAV 1.5.5/12345/Fri Dec 18 04:00:00 2026", false)]
    [InlineData("ClamAV 1.5.5", false)]
    [InlineData("ClamAV 1.5.5/0/Thu Dec 17 10:00:00 2026", false)]
    [InlineData("COMMAND UNAVAILABLE", false)]
    public void ScannerRequiresCurrentTimestampAndSerial(string reply, bool expected) =>
        Assert.Equal(expected, ClamDefinitions.Current(reply, new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc)));

    [Theory]
    [InlineData("report", 7)]
    [InlineData("invoice", 14)]
    [InlineData("contract", 30)]
    public void ReviewDatesUseCalendarDays(string category, int days)
    {
        var date = new DateOnly(2028, 2, 26);
        Assert.Equal(date.AddDays(days), DocumentService.Due(category, date, date));
        Assert.Throws<ModuleException>(() => DocumentService.Due(category, date.AddDays(1), date));
        Assert.Throws<ModuleException>(() => DocumentService.Due(null, date, date));
    }

    [Fact]
    public void TextFilesMustBeUtf8WithoutNullBytes()
    {
        Assert.True(UploadRules.Matches("txt", "Öffnung"u8));
        Assert.False(UploadRules.Matches("txt", [0xff, 0xfe, 0x41]));
        Assert.False(UploadRules.Matches("txt", "a\0b"u8));
        Assert.Throws<ModuleException>(() => UploadRules.FileName("../Plan.pdf", "pdf"));
    }
}
