using System.Net;
using Npgsql;

namespace CraftOS.Host.Persistence;

public static class DatabaseAccess
{
    public const string RuntimeRole = "craftos_host_runtime";
    public const string MigrationRole = "craftos_host_migrator";

    private static readonly HashSet<string> AllowedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Host", "Port", "Database", "Username", "Password", "SSL Mode", "Root Certificate"
    };

    // Only operators supply this file. Never include a path, connection value or nested
    // provider exception in diagnostics. An empty configuration is not a fallback.
    public static NpgsqlConnectionStringBuilder ReadFile(string? path, string role)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("Database connection file is not configured.");
        string input;
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new StreamReader(stream);
            var buffer = new char[8193];
            var length = reader.ReadBlock(buffer);
            if (length == buffer.Length)
                throw new InvalidOperationException("Database connection file exceeds the permitted length.");
            input = new string(buffer, 0, length).Trim();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new InvalidOperationException("Database connection file could not be read.");
        }
        return Parse(input, role);
    }

    public static NpgsqlConnectionStringBuilder Parse(string input, string role)
    {
        NpgsqlConnectionStringBuilder settings;
        try
        {
            settings = new NpgsqlConnectionStringBuilder(input);
        }
        catch (Exception error) when (error is ArgumentException or FormatException or InvalidCastException or OverflowException)
        {
            throw new InvalidOperationException("Invalid database connection settings.");
        }

        if (role is not (RuntimeRole or MigrationRole) || settings.Username != role ||
            string.IsNullOrWhiteSpace(settings.Password) || string.IsNullOrWhiteSpace(settings.Database) ||
            string.IsNullOrWhiteSpace(settings.Host) || settings.Host.Contains(',') ||
            settings.PersistSecurityInfo || settings.IncludeErrorDetail || settings.NoResetOnClose ||
            settings.Multiplexing || settings.Keys.Cast<string>().Any(key => !AllowedKeys.Contains(key) &&
                !(StringComparer.OrdinalIgnoreCase.Equals(key, "Pooling") && role == MigrationRole)))
            throw new InvalidOperationException("Database connection settings do not meet the role or safety requirements.");

        var loopback = IPAddress.TryParse(settings.Host, out var address) && IPAddress.IsLoopback(address);
        if (!loopback && settings.SslMode != SslMode.VerifyFull)
            throw new InvalidOperationException("A non-loopback connection requires TLS verification (VerifyFull).");

        settings.Pooling = role == RuntimeRole;
        settings.Timeout = 5;
        settings.CommandTimeout = 10;
        settings.ApplicationName = role == RuntimeRole ? "CraftOS Host" : "CraftOS Migrator";
        return settings;
    }
}
