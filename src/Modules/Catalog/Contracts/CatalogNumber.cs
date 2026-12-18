namespace CraftOS.Catalog.Contracts.V1;

public static class CatalogNumber
{
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 48 || value.Any(char.IsControl)) return null;
        var key = value.Trim();
        if (!char.IsAsciiLetterOrDigit(key[0]) || key.Any(c => !char.IsAsciiLetterOrDigit(c) &&
            c is not ('.' or '_' or '-' or '/'))) return null;
        return key.ToUpperInvariant();
    }
}
