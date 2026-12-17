using System.Globalization;

namespace CraftOS.Documents;

public static class ClamDefinitions
{
    public static bool Current(string version, DateTime now)
    {
        if (!version.StartsWith("ClamAV ", StringComparison.Ordinal)) return false;
        var fields = version.Split('/');
        if (fields.Length != 3 || !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var serial)
            || serial <= 0) return false;
        var styles = DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal;
        return DateTime.TryParseExact(fields[2], "ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture, styles, out var at)
            && at >= now.AddDays(-7) && at <= now.AddHours(1);
    }
}
