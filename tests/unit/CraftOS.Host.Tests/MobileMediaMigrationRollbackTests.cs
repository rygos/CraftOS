using CraftOS.Documents;
using CraftOS.Host.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace CraftOS.Host.Tests;

// Explicit migration test selected only by the isolated Host and restore fixtures.
// Never target the installation database or expose a downgrade command.
public sealed class MobileMediaMigrationRollbackTests
{
    // Both directions of mixing must fail, even for one complete policy
    // or for just its USING clause with the original WITH CHECK left intact.
    private static string[] PolicyDrift(bool restored) =>
    [
        restored
            ? """
              ALTER POLICY document_read ON documents.file_index USING (EXISTS (SELECT 1 FROM documents.file_version v
                  WHERE (v.tenant_id,v.id)=(file_index.tenant_id,file_index.version_id) AND v.state='ready'))
              """
            : """
              ALTER POLICY document_read ON documents.file_index USING (EXISTS (SELECT 1 FROM documents.file_version v
                  WHERE v.tenant_id=file_index.tenant_id AND v.id=file_index.version_id AND v.state='ready'))
              """,
        restored
            ? """
              ALTER POLICY document_update ON documents.file_version
                  USING (current_setting('craftos.operation',true)='dms.scan' AND state IN ('pending','unavailable')
                      AND EXISTS (SELECT 1 FROM documents.document_record d
                          WHERE (d.tenant_id,d.id)=(file_version.tenant_id,file_version.document_id)
                              AND d.owner_membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid))
              """
            : """
              ALTER POLICY document_update ON documents.file_version
                  USING (current_setting('craftos.operation',true)='dms.scan'
                      AND state::text=ANY(ARRAY['pending'::varchar,'unavailable'::varchar]::text[])
                      AND EXISTS (SELECT 1 FROM documents.document_record d
                          WHERE d.tenant_id=file_version.tenant_id AND d.id=file_version.document_id
                              AND d.owner_membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid))
              """,
        // Keep the same UUID column dependencies but change the operator or correlated column pairing.
        """
        ALTER POLICY document_read ON documents.review_notice USING (
            responsible_id = nullif(current_setting('craftos.membership_id',true),'')::uuid AND EXISTS (
                SELECT 1 FROM documents.document_record d WHERE d.tenant_id=review_notice.tenant_id AND d.id<>review_notice.document_id))
        """,
        """
        ALTER POLICY document_read ON documents.review_notice USING (
            responsible_id = nullif(current_setting('craftos.membership_id',true),'')::uuid AND EXISTS (
                SELECT 1 FROM documents.document_record d WHERE (d.id,d.tenant_id)=(review_notice.tenant_id,review_notice.document_id)))
        """,
        "ALTER POLICY segment_add ON documents.search_segment WITH CHECK (current_setting('craftos.operation',true)::varchar(4)='dms.scan' OR current_setting('craftos.search_backfill',true)='verified')",
        "ALTER POLICY segment_add ON documents.search_segment WITH CHECK (current_setting('craftos.operation',true) COLLATE \"C\"='dms.scan' OR current_setting('craftos.search_backfill',true)='verified')",
        "ALTER POLICY segment_add ON documents.search_segment WITH CHECK (lower(current_setting('craftos.operation',true))='dms.scan' OR current_setting('craftos.search_backfill',true)='verified')",
        "ALTER POLICY recognition_read ON documents.recognized_text TO craftos_documents_owner",
        "DROP POLICY recognition_read ON documents.recognized_text; CREATE POLICY recognition_read ON documents.recognized_text FOR DELETE TO craftos_host_runtime USING (true)",
        "DROP POLICY recognition_read ON documents.recognized_text; CREATE POLICY recognition_read ON documents.recognized_text AS RESTRICTIVE FOR SELECT TO craftos_host_runtime USING (true)",
        // An absent clause is distinct from an explicit TRUE.
        "DROP POLICY recognition_read ON documents.recognized_text; CREATE POLICY recognition_read ON documents.recognized_text FOR SELECT TO craftos_host_runtime",
        "ALTER POLICY recognition_read ON documents.recognized_text RENAME TO renamed_read",
        "ALTER POLICY document_update ON documents.file_version WITH CHECK (true)"
    ];

    // Even a redundant direct column grant, or an invisible dropped tail,
    // must not be accepted as the supported physical or compact layout.
    private static string[] MarkerDrift() =>
    [
        "ALTER TABLE documents.document_record RENAME COLUMN mobile_reservation_id TO moved_marker",
        "ALTER TABLE documents.document_record ADD COLUMN extra uuid",
        "ALTER TABLE documents.document_record ADD COLUMN extra uuid; ALTER TABLE documents.document_record DROP COLUMN extra",
        "ALTER TABLE documents.document_record ALTER COLUMN title TYPE varchar(159)",
        "ALTER TABLE documents.document_record ALTER COLUMN mobile_reservation_id SET DEFAULT '00000000-0000-0000-0000-000000000001'",
        "ALTER TABLE documents.document_record DROP CONSTRAINT ck_document_mobile_origin, ADD CONSTRAINT ck_document_mobile_origin CHECK (mobile_reservation_id IS NULL OR property_id IS NOT NULL)",
        "GRANT SELECT (mobile_reservation_id) ON documents.document_record TO craftos_host_runtime",
        "GRANT UPDATE (mobile_reservation_id) ON documents.document_record TO craftos_host_runtime",
        "GRANT SELECT (mobile_reservation_id) ON documents.document_record TO craftos_host_migrator"
    ];

    // Only on the disposable, still empty ledgers. Put all original definitions
    // back around a re-added marker so its new physical slot is the only change.
    private const string DetachMarker = """
        ALTER TABLE documents.mobile_media_reservation DROP CONSTRAINT fk_mobile_media_root;
        ALTER TABLE documents.document_record DROP CONSTRAINT fk_document_mobile_reservation,
            DROP CONSTRAINT ak_document_mobile_origin, DROP CONSTRAINT ck_document_mobile_origin;
        DROP POLICY mobile_origin_hidden ON documents.document_record;
        """;
    private const string AttachMarker = """
        ALTER TABLE documents.document_record ADD CONSTRAINT ck_document_mobile_origin CHECK (
            mobile_reservation_id IS NULL OR (mobile_reservation_id <> '00000000-0000-0000-0000-000000000000'::uuid
                AND property_id IS NOT NULL AND project_id IS NOT NULL AND equipment_id IS NULL AND NOT team
                AND revision=1 AND NOT incoming AND category IS NULL AND document_date IS NULL
                AND responsible_id IS NULL AND due_on IS NULL AND completed_at IS NULL));
        ALTER TABLE documents.document_record ADD CONSTRAINT ak_document_mobile_origin UNIQUE (tenant_id,id,mobile_reservation_id);
        ALTER TABLE documents.mobile_media_reservation ADD CONSTRAINT fk_mobile_media_root FOREIGN KEY (tenant_id,document_id,link_id)
            REFERENCES documents.document_record(tenant_id,id,mobile_reservation_id) DEFERRABLE INITIALLY DEFERRED;
        ALTER TABLE documents.document_record ADD CONSTRAINT fk_document_mobile_reservation FOREIGN KEY
            (tenant_id,mobile_reservation_id,id,actor_id,owner_membership_id,customer_id,property_id,project_id)
            REFERENCES documents.mobile_media_reservation(tenant_id,link_id,document_id,actor_id,membership_id,customer_id,site_id,project_id)
            DEFERRABLE INITIALLY DEFERRED;
        CREATE POLICY mobile_origin_hidden ON documents.document_record AS RESTRICTIVE TO craftos_host_runtime
            USING (mobile_reservation_id IS NULL) WITH CHECK (mobile_reservation_id IS NULL);
        """;
    private static string[] EmptyMarkerDrift() =>
    [
        DetachMarker + """
            ALTER TABLE documents.document_record DROP COLUMN mobile_reservation_id;
            ALTER TABLE documents.document_record ADD COLUMN mobile_reservation_id uuid;
            """ + AttachMarker,
        DetachMarker + """
            CREATE DOMAIN documents.marker_uuid AS uuid;
            ALTER TABLE documents.document_record ALTER COLUMN mobile_reservation_id TYPE documents.marker_uuid;
            """ + AttachMarker,
        """
        ALTER TABLE documents.mobile_media_reservation DROP CONSTRAINT fk_mobile_media_root,
            ADD CONSTRAINT fk_mobile_media_root FOREIGN KEY (tenant_id,document_id,link_id)
            REFERENCES documents.document_record(tenant_id,mobile_reservation_id,id) DEFERRABLE INITIALLY DEFERRED
        """,
        """
        CREATE TABLE documents.other_root (tenant_id uuid,id uuid,mobile_reservation_id uuid,UNIQUE (tenant_id,id,mobile_reservation_id));
        ALTER TABLE documents.mobile_media_reservation DROP CONSTRAINT fk_mobile_media_root,
            ADD CONSTRAINT fk_mobile_media_root FOREIGN KEY (tenant_id,document_id,link_id)
            REFERENCES documents.other_root(tenant_id,id,mobile_reservation_id) DEFERRABLE INITIALLY DEFERRED
        """,
        """
        ALTER TABLE documents.document_record DROP CONSTRAINT fk_document_mobile_reservation,
            ADD CONSTRAINT fk_document_mobile_reservation FOREIGN KEY
            (tenant_id,mobile_reservation_id,id,owner_membership_id,actor_id,customer_id,property_id,project_id)
            REFERENCES documents.mobile_media_reservation(tenant_id,link_id,document_id,actor_id,membership_id,customer_id,site_id,project_id)
            DEFERRABLE INITIALLY DEFERRED
        """
    ];

    [Fact(Explicit = true)]
    public async Task ActualEfMigrationProtectsPrivateMediaHistory()
    {
        var phase = Environment.GetEnvironmentVariable("CRAFTOS_QA_MEDIA_PHASE");
        Assert.True(phase is "legacy" or "empty" or "fresh" or "nonempty" or "restored" or "restored-legacy" or "reapplied" or "repeat" or "restored-reapply" or "restored-empty");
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
        async Task Reapply()
        {
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
            await migrator.MigrateAsync(migrations[^2], ct);
            Assert.Equal(migrations[..^1], await History());
            Assert.True(await NoPrivateCatalog());
            await migrator.MigrateAsync(cancellationToken: ct);
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
            Assert.False(documents.Database.HasPendingModelChanges());
        }

        if (phase is "fresh" or "restored" or "restored-empty" or "reapplied" or "repeat" or "restored-reapply")
        {
            if (phase == "fresh")
            {
                Assert.Empty(await History());
                await migrator.MigrateAsync(cancellationToken: ct);
            }
            if (phase is "repeat" or "restored-reapply") await Reapply();
            // A logical restore must be ready before even re-running the migrator.
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
            Assert.False(documents.Database.HasPendingModelChanges());
            await migrator.MigrateAsync(cancellationToken: ct);
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
            // Each deliberate mutation is synthetic, private and rolled back.
            // Verify catalog pins and exact function ACL, including generic child
            // policy drift and additional inbound references never re-pinned.
            // Control: exact constraints and policy, unchanged column and slot.
            if (phase != "restored")
            {
                await using var control = await documents.Database.BeginTransactionAsync(ct);
                try
                {
                    await documents.Database.ExecuteSqlRawAsync(DetachMarker + AttachMarker, ct);
                    Assert.True(await Guard());
                }
                finally { await control.RollbackAsync(ct); }
            }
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
            }.Concat(PolicyDrift(phase is "restored" or "restored-empty" or "restored-reapply"))
                .Concat(MarkerDrift())
                .Concat(phase == "restored" ? [] : EmptyMarkerDrift())
                .Concat(phase is "restored" or "restored-empty"
                    ? new[] { "REVOKE ALL ON documents.mobile_media_receipt FROM PUBLIC" } : [])
                .Concat(phase == "fresh" ? new[] { "ALTER TABLE documents.document_record ALTER COLUMN mobile_reservation_id SET NOT NULL" } : []))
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
        if (phase is "empty" or "restored-legacy")
        {
            Assert.Equal(migrations[..^1], await History());
            // Run EF's exact upgrade SQL in a rollback-only transaction. Recreating a
            // mutated policy by hand here would silently mix the two reference forms.
            var upgrade = migrator.GenerateScript(migrations[^2], migrations[^1], MigrationsSqlGenerationOptions.NoTransactions);
            var changes = PolicyDrift(phase == "restored-legacy")
                .Append("ALTER POLICY document_read ON documents.file_version USING (true)")
                .Select(statement => (statement, "Existing DMS policy definitions differ"))
                .Append(("ALTER TABLE documents.document_record ADD COLUMN before_marker uuid", "Unexpected private media marker layout"))
                .Append(("ALTER TABLE documents.document_record ADD COLUMN unrelated integer; ALTER TABLE documents.document_record DROP COLUMN unrelated",
                    "Unexpected private media marker layout"))
                .Append(("ALTER TABLE documents.document_record ALTER COLUMN title TYPE varchar(159)", "Unexpected private media marker bindings"));
            foreach (var (statement, expected) in changes)
            {
                await using var transaction = await documents.Database.BeginTransactionAsync(ct);
                try
                {
                    await documents.Database.ExecuteSqlRawAsync(statement, ct);
                    await using var command = connection.CreateCommand();
                    command.CommandText = upgrade;
                    var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(ct));
                    Assert.Equal("P0001", error.SqlState);
                    Assert.Equal(expected, error.MessageText);
                }
                finally { await transaction.RollbackAsync(ct); }
                Assert.Equal(migrations[..^1], await History());
                Assert.True(await NoPrivateCatalog());
            }
            await migrator.MigrateAsync(cancellationToken: ct);
            Assert.Equal(migrations, await History());
            Assert.True(await Guard());
            Assert.False(documents.Database.HasPendingModelChanges());
            if (phase == "empty") await Reapply();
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
