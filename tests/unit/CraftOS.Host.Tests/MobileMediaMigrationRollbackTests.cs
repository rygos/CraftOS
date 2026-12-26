using CraftOS.Documents;
using CraftOS.Host.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace CraftOS.Host.Tests;

// Explicit migration test selected ONLY by the synthetic host-smoke fixture.
// Never target the installation database or expose a downgrade command.
public sealed class MobileMediaMigrationRollbackTests
{
    [Fact(Explicit = true)]
    public async Task ActualEfMigrationProtectsPrivateMediaHistory()
    {
        var phase = Environment.GetEnvironmentVariable("CRAFTOS_QA_MEDIA_PHASE");
        Assert.True(phase is "legacy" or "empty" or "fresh" or "nonempty");
        var settings = DatabaseAccess.ReadFile(Environment.GetEnvironmentVariable("CRAFTOS_QA_MEDIA_CONN"),
            DatabaseAccess.MigrationRole);
        Assert.Equal("127.0.0.1", settings.Host);
        Assert.Matches(@"\Amedia_rollback_[0-9a-f]{32}\z", settings.Database);
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(ct);
        var options = new DbContextOptionsBuilder<DocumentsDbContext>();
        DocumentsDbContext.Configure(options, connection);
        await using var documents = new DocumentsDbContext(options.Options);
        Assert.True(await documents.Database.SqlQuery<bool>($"""
            SELECT (current_database() = {settings.Database} AND current_user = 'craftos_host_migrator'
                AND session_user = current_user AND EXISTS (
                    SELECT 1 FROM pg_database WHERE datname=current_database()
                    AND shobj_description(oid, 'pg_database')='CraftOS disposable private media rollback QA')) AS "Value"
            """).SingleAsync(ct));
        await documents.Database.ExecuteSqlRawAsync("SET lock_timeout='4s'; SET statement_timeout='9s'; SET ROLE craftos_documents_owner;", ct);
        var migrations = documents.Database.GetMigrations().ToArray();
        Assert.Equal(7, migrations.Length);
        Assert.EndsWith("_TemplateLogo", migrations[^2]);
        Assert.EndsWith("_MobileMediaPrivateLedger", migrations[^1]);
        var migrator = documents.GetService<IMigrator>();
        async Task<string[]> History() => (await documents.Database.GetAppliedMigrationsAsync(ct)).ToArray();
        Task<bool> Guard() => documents.Database.SqlQueryRaw<bool>("SELECT documents.mobile_media_private_ok() AS \"Value\"").SingleAsync(ct);
        Task<bool> NoPrivateCatalog() => documents.Database.SqlQueryRaw<bool>("""
            SELECT (to_regclass('documents.mobile_media_reservation') IS NULL
                AND to_regclass('documents.mobile_media_receipt') IS NULL
                AND to_regprocedure('documents.mobile_media_private_ok()') IS NULL
                AND to_regprocedure('documents.check_mobile_media_receipt()') IS NULL
                AND NOT EXISTS (SELECT 1 FROM pg_attribute WHERE attrelid='documents.document_record'::regclass
                    AND attname='mobile_reservation_id' AND attnum>0 AND NOT attisdropped)
                AND NOT EXISTS (SELECT 1 FROM pg_policy WHERE starts_with(polname,'mobile_contract_')
                    OR polname IN ('mobile_origin_hidden','mobile_empty_rollback'))
                AND documents.runtime_grants_ok() AND documents.storage_grants_ok()
                AND documents.versions_grants_ok() AND documents.search_grants_ok()) AS "Value"
            """).SingleAsync(ct);

        if (phase == "legacy")
        {
            Assert.Empty(await History());
            await migrator.MigrateAsync(migrations[^2], ct);
            Assert.Equal(migrations[..^1], await History());
            Assert.True(await NoPrivateCatalog());
            return;
        }
        if (phase == "fresh")
        {
            Assert.Empty(await History());
            await migrator.MigrateAsync(cancellationToken: ct);
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
            Assert.False(documents.Database.HasPendingModelChanges());
            await migrator.MigrateAsync(cancellationToken: ct);
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
            // Each deliberate mutation is synthetic, private and rolled back.
            // Verify catalog pins and exact function ACL, including generic child
            // policy drift and additional inbound references never re-pinned.
            var drift = 0;
            foreach (var statement in new[]
            {
                "ALTER TABLE documents.mobile_media_reservation NO FORCE ROW LEVEL SECURITY",
                "ALTER TABLE documents.mobile_media_receipt DISABLE ROW LEVEL SECURITY",
                "ALTER POLICY mobile_origin_hidden ON documents.document_record USING (true)",
                "ALTER POLICY document_read ON documents.file_version USING (true)",
                "ALTER TABLE documents.mobile_media_reservation ALTER COLUMN captured_at DROP NOT NULL",
                "ALTER TABLE documents.mobile_media_reservation ALTER CONSTRAINT fk_mobile_media_file NOT DEFERRABLE",
                "ALTER TABLE documents.mobile_media_receipt DROP CONSTRAINT ck_mobile_media_receipt_time",
                "CREATE INDEX private_extra_idx ON documents.mobile_media_receipt (committed_at)",
                "ALTER TABLE documents.mobile_media_receipt DISABLE TRIGGER mobile_media_receipt_released",
                "ALTER FUNCTION documents.mobile_media_private_ok() VOLATILE",
                "ALTER FUNCTION documents.mobile_media_private_ok() RESET search_path",
                "ALTER FUNCTION documents.check_mobile_media_receipt() RESET search_path",
                "GRANT SELECT (tenant_id) ON documents.mobile_media_reservation TO craftos_host_runtime",
                // Only the explicit column ACL check can detect a different grantee here.
                "GRANT SELECT (tenant_id) ON documents.mobile_media_receipt TO craftos_host_migrator",
                "REVOKE EXECUTE ON FUNCTION documents.mobile_media_private_ok() FROM craftos_host_runtime",
                "GRANT EXECUTE ON FUNCTION documents.mobile_media_private_ok() TO craftos_host_runtime WITH GRANT OPTION",
                "GRANT EXECUTE ON FUNCTION documents.mobile_media_private_ok() TO PUBLIC",
                "GRANT EXECUTE ON FUNCTION documents.check_mobile_media_receipt() TO craftos_host_runtime",
                "ALTER TABLE documents.mobile_media_receipt ADD COLUMN drift boolean",
                "REVOKE USAGE ON SCHEMA documents FROM craftos_host_runtime",
                "CREATE TABLE documents.private_extra_fk (tenant_id uuid,link_id uuid,FOREIGN KEY (tenant_id,link_id) REFERENCES documents.mobile_media_reservation (tenant_id,link_id))"
            })
            {
                drift++;
                await using var transaction = await documents.Database.BeginTransactionAsync(ct);
                try
                {
                    await documents.Database.ExecuteSqlRawAsync(statement, ct);
                    Assert.False(await Guard(), $"Unexpected acceptance of private media catalog drift #{drift}.");
                }
                finally { await transaction.RollbackAsync(ct); }
                Assert.True(await Guard());
            }
            return;
        }
        if (phase == "empty")
        {
            Assert.Equal(migrations[..^1], await History());
            // An altered preexisting policy must fail preflight, not become
            // a new accepted semantic snapshot. Restore the exact old policy.
            await documents.Database.ExecuteSqlRawAsync("ALTER POLICY document_read ON documents.file_version USING (true)", ct);
            try
            {
                var error = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync(cancellationToken: ct));
                var postgres = Assert.IsType<PostgresException>(error.GetBaseException());
                Assert.Equal("P0001", postgres.SqlState);
                Assert.Equal("Existing DMS policy definitions differ", postgres.MessageText);
                Assert.Equal(migrations[..^1], await History());
            }
            finally
            {
                await documents.Database.ExecuteSqlRawAsync("""
                    ALTER POLICY document_read ON documents.file_version
                    USING (EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id)) AND (state = 'ready' OR EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id) AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid)));
                    """, ct);
            }
            Assert.True(await NoPrivateCatalog());
            await migrator.MigrateAsync(cancellationToken: ct);
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
            await migrator.MigrateAsync(migrations[^2], ct);
            Assert.Equal(migrations[..^1], await History());
            Assert.True(await NoPrivateCatalog());
            await migrator.MigrateAsync(cancellationToken: ct);
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
            Assert.False(documents.Database.HasPendingModelChanges());
            return;
        }

        Assert.Equal(migrations, await History());
        Assert.True(await Guard());
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync(migrations[^2], ct));
        var cause = Assert.IsType<PostgresException>(refused.GetBaseException());
        Assert.Equal("P0001", cause.SqlState);
        Assert.Equal("Mobile media history cannot be removed by downgrade; restore a verified pre-upgrade backup.", cause.MessageText);
        Assert.Equal(migrations, await History());
        Assert.True(await Guard());
        Assert.True(await documents.Database.SqlQueryRaw<bool>("""
            SELECT NOT EXISTS (SELECT 1 FROM pg_policy WHERE polname='mobile_empty_rollback'
                OR starts_with(polname,'mobile_contract_')) AS "Value"
            """).SingleAsync(ct));
    }
}
