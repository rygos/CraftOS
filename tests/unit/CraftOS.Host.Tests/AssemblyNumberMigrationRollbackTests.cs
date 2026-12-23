using CraftOS.Catalog;
using CraftOS.Host.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace CraftOS.Host.Tests;

// Explicit integration case: host_smoke creates the isolated database and
// selects this test twice. No production downgrade command or database.
public sealed class AssemblyNumberMigrationRollbackTests
{
    [Fact(Explicit = true)]
    public async Task ActualEfMigrationProtectsNonemptyHistory()
    {
        var phase = Environment.GetEnvironmentVariable("CRAFTOS_QA_ASSEMBLY_PHASE");
        Assert.True(phase is "empty" or "nonempty");
        var settings = DatabaseAccess.ReadFile(Environment.GetEnvironmentVariable("CRAFTOS_QA_ASSEMBLY_CONN"),
            DatabaseAccess.MigrationRole);
        Assert.Equal("127.0.0.1", settings.Host);
        Assert.Matches(@"\Aassembly_rollback_[0-9a-f]{32}\z", settings.Database);
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(ct);
        var options = new DbContextOptionsBuilder<CatalogDbContext>();
        CatalogDbContext.Configure(options, connection);
        await using var catalog = new CatalogDbContext(options.Options);
        Assert.True(await catalog.Database.SqlQuery<bool>($"""
            SELECT (current_database() = {settings.Database} AND current_user = 'craftos_host_migrator'
                AND session_user = current_user AND EXISTS (
                    SELECT 1 FROM pg_database WHERE datname=current_database()
                    AND shobj_description(oid, 'pg_database')='CraftOS disposable assembly rollback QA')) AS "Value"
            """).SingleAsync(ct));
        await catalog.Database.ExecuteSqlRawAsync("SET lock_timeout='4s'; SET statement_timeout='9s'; SET ROLE craftos_catalog_owner;", ct);
        var migrations = catalog.Database.GetMigrations().ToArray();
        Assert.Equal(4, migrations.Length);
        Assert.EndsWith("_AssemblyVersions", migrations[^2]);
        Assert.EndsWith("_AssemblyNumberLedger", migrations[^1]);
        var migrator = catalog.GetService<IMigrator>();
        async Task<string[]> History() => (await catalog.Database.GetAppliedMigrationsAsync(ct)).ToArray();
        Task<bool> Guard() => catalog.Database.SqlQueryRaw<bool>("SELECT catalog.assembly_number_ledger_ok() AS \"Value\"").SingleAsync(ct);
        if (phase == "empty")
        {
            Assert.Empty(await History());
            await migrator.MigrateAsync(cancellationToken: ct);
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
            await migrator.MigrateAsync(migrations[^2], ct);
            Assert.Equal(migrations[..^1], await History());
            Assert.True(await catalog.Database.SqlQueryRaw<bool>("""
                SELECT (to_regclass('catalog.assembly_number_claim') IS NULL
                    AND to_regclass('catalog.assembly_number_edition') IS NULL
                    AND to_regclass('catalog.assembly_number_floor') IS NULL
                    AND to_regclass('catalog.assembly_create_receipt') IS NULL
                    AND to_regprocedure('catalog.assembly_number_ledger_ok()') IS NULL
                    AND NOT EXISTS (SELECT 1 FROM information_schema.columns
                        WHERE table_schema='catalog' AND table_name='assembly_head' AND column_name='number_claim_id')
                    AND catalog.assemblies_grants_ok()) AS "Value"
                """).SingleAsync(ct));
            await migrator.MigrateAsync(cancellationToken: ct);
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
        }
        else
        {
            Assert.Equal(migrations, await History());
            var error = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync(migrations[^2], ct));
            var postgres = Assert.IsType<PostgresException>(error.GetBaseException());
            Assert.Equal("P0001", postgres.SqlState);
            Assert.Equal("assembly number history is not empty; rollback refused", postgres.MessageText);
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
            Assert.True(await catalog.Database.SqlQueryRaw<bool>("""
                SELECT NOT EXISTS (SELECT 1 FROM pg_policy
                    WHERE polname='assembly_number_empty_check') AS "Value"
                """).SingleAsync(ct));
        }
    }
}
