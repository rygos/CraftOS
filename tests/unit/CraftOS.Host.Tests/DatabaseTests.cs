using CraftOS.Host.Persistence;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class DatabaseTests
{
    const string Valid = "Host=127.0.0.1;Database=craftos;Username=craftos_host_runtime;Password=synthetic";

    [Theory]
    [InlineData("postgres")]
    [InlineData("craftos_host_migrator")]
    [InlineData("craftos_host_owner")]
    public void RuntimeRejectsPrivilegedAndMigrationIdentities(string role)
    {
        Assert.Throws<InvalidOperationException>(() =>
            DatabaseAccess.Parse(Valid.Replace("craftos_host_runtime", role), DatabaseAccess.RuntimeRole));
    }

    [Theory]
    [InlineData("Passfile=/not/allowed")]
    [InlineData("No Reset On Close=true")]
    [InlineData("Multiplexing=true")]
    [InlineData("Options=-crole=craftos_host_owner")]
    [InlineData("Persist Security Info=true")]
    [InlineData("Include Error Detail=true")]
    public void RuntimeRejectsOptionsThatWeakenTheConnectionBoundary(string option)
    {
        Assert.Throws<InvalidOperationException>(() => DatabaseAccess.Parse($"{Valid};{option}", DatabaseAccess.RuntimeRole));
    }

    [Fact]
    public void MigrationDoesNotReusePooledConnections()
    {
        const string input = "Host=127.0.0.1;Database=craftos;Username=craftos_host_migrator;Password=synthetic;Pooling=true";
        Assert.False(DatabaseAccess.Parse(input, DatabaseAccess.MigrationRole).Pooling);
    }

    [Fact]
    public void MissingFileReportsNoConnectionDetails()
    {
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var error = Assert.Throws<InvalidOperationException>(() => DatabaseAccess.ReadFile(missing, DatabaseAccess.RuntimeRole));
        Assert.DoesNotContain(missing, error.Message);
        Assert.Null(error.InnerException);
    }

    [Theory]
    [InlineData("Host=db.invalid;SSL Mode=Require")]
    [InlineData("Host=localhost")]
    [InlineData("Host=/run/postgresql")]
    [InlineData("Host=127.0.0.1,db.invalid")]
    public void RuntimeRejectsUnverifiedOrAmbiguousDatabaseHost(string target)
    {
        Assert.Throws<InvalidOperationException>(() => DatabaseAccess.Parse(
            Valid.Replace("Host=127.0.0.1", target), DatabaseAccess.RuntimeRole));
    }

    [Fact]
    public void RuntimeAcceptsVerifiedTlsForRemoteHost()
    {
        var parsed = DatabaseAccess.Parse(Valid.Replace("127.0.0.1", "db.invalid") + ";SSL Mode=VerifyFull",
            DatabaseAccess.RuntimeRole);
        Assert.Equal(Npgsql.SslMode.VerifyFull, parsed.SslMode);
        Assert.True(parsed.Pooling);
    }
}
