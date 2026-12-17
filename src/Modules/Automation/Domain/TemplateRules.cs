using System.Text;

namespace CraftOS.Automation;

public static class TemplateRules
{
    private sealed record Part(string Value, bool Variable);
    public static string[]? Variables(string body) =>
        Parse(body)?.Where(p => p.Variable).Select(p => p.Value).Distinct(StringComparer.Ordinal).ToArray();

    public static string? Resolve(string body, IReadOnlyDictionary<string, string> values)
    {
        if (Parse(body) is not { } parts) return null;
        var output = new StringBuilder();
        foreach (var part in parts)
        {
            if (part.Variable)
            {
                if (!values.TryGetValue(part.Value, out var value) || string.IsNullOrWhiteSpace(value)) return null;
                output.Append(value);
            }
            else output.Append(part.Value);
            if (output.Length > 16000) return null;
        }
        return output.ToString();
    }

    private static bool Allowed(string name)
    {
        if (name is "firma" or "rechtsform" or "sitz" or "datum" or "empfaenger" or "betreff" or "text") return true;
        if (!name.StartsWith("feld.", StringComparison.Ordinal) || name.Length is < 6 or > 35) return false;
        var code = name[5..];
        return char.IsAsciiLetterUpper(code[0]) &&
            code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_');
    }

    private static List<Part>? Parse(string body)
    {
        if (string.IsNullOrWhiteSpace(body) || body.Length > 6000) return null;
        var parts = new List<Part>();
        var index = 0;
        var count = 0;
        while (index < body.Length)
        {
            var next = body.IndexOfAny(['{', '}'], index);
            if (next < 0)
            {
                parts.Add(new(body[index..], false));
                break;
            }
            if (!body.AsSpan(next).StartsWith("{{", StringComparison.Ordinal) || ++count > 80) return null;
            if (next > index) parts.Add(new(body[index..next], false));
            var end = body.IndexOf("}}", next + 2, StringComparison.Ordinal);
            if (end < 0 || !Allowed(body[(next + 2)..end])) return null;
            parts.Add(new(body[(next + 2)..end], true));
            index = end + 2;
        }
        return parts;
    }
}
