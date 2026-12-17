using CraftOS.Automation;
using CraftOS.Context;
using CraftOS.Documents;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class TemplateRuleTests
{
    [Theory]
    [InlineData("{{firma.name}}")]
    [InlineData("{{kunde}}")]
    [InlineData("{{feld.}}")]
    [InlineData("{{feld.geheim}}")]
    [InlineData("{{feld.11}}")]
    [InlineData("{{ feld.X }}")]
    [InlineData("{{firma")]
    [InlineData("{{firma}}}")]
    [InlineData("statisch }")]
    public void OnlyDeclaredTokensAreAccepted(string value) => Assert.Null(TemplateRules.Variables(value));

    [Fact]
    public void ValuesAreNeverInterpretedAgain()
    {
        const string body = "{{firma}} / {{feld.TELEFON}} / {{firma}}";
        var variables = TemplateRules.Variables(body);
        Assert.NotNull(variables);
        Assert.Equal(["firma", "feld.TELEFON"], variables);
        var data = new Dictionary<string, string> { ["firma"] = "Nord" };
        Assert.Null(TemplateRules.Resolve(body, data));
        data["feld.TELEFON"] = "{{sitz}}";
        Assert.Equal("Nord / {{sitz}} / Nord", TemplateRules.Resolve(body, data));
        Assert.Null(TemplateRules.Variables(string.Concat(Enumerable.Repeat("{{firma}}", 81))));
        Assert.Null(TemplateRules.Resolve("{{firma}}{{firma}}{{firma}}",
            new Dictionary<string, string> { ["firma"] = new string('a', 6000) }));
    }

    [Fact]
    public void RequiredInputsAndLineLimitsAreChecked()
    {
        Assert.Equal("Ziel\nBüro", FormService.Clean(" Ziel\r\nBüro  ", 20, 2));
        foreach (var value in new[] { "    ", "A\nB", "A\tB", "x\u202e", new string('A', 21) })
            Assert.Throws<ModuleException>(() => FormService.Clean(value, 20));
    }
}
