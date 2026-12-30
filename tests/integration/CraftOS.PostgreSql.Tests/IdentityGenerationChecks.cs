using CraftOS.Identity;
using CraftOS.Identity.Contracts.V1;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Security.Cryptography;
using OtpNet;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

// Runs the actual Identity services/EF migration with the disposable runner's
// own database and roles. No installed account, production keyring or real user.
internal static class IdentityGenerationChecks
{
    private static void Require(bool good, string label)
    {
        Assert.True(good, label);
        Console.WriteLine("ok - " + label);
    }

    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false };
        await using var conn = new NpgsqlConnection(builder.ConnectionString);
        await conn.OpenAsync(ct);
        var options = new DbContextOptionsBuilder<IdentityDbContext>(); IdentityDbContext.Configure(options, conn);
        await using var db = new IdentityDbContext(options.Options);
        async Task<long> Count(string sql)
        {
            await using var q = new NpgsqlCommand(sql, conn);
            return Convert.ToInt64(await q.ExecuteScalarAsync(ct));
        }
        async Task<bool> Bool(string sql)
        {
            await using var q = new NpgsqlCommand(sql, conn);
            return Convert.ToBoolean(await q.ExecuteScalarAsync(ct));
        }
        async Task Role(string sql)
        {
            await using var q = new NpgsqlCommand(sql, conn);
            await q.ExecuteNonQueryAsync(ct);
        }
        await Role("CREATE ROLE craftos_identity_owner NOLOGIN; CREATE ROLE craftos_host_runtime NOLOGIN; CREATE SCHEMA identity AUTHORIZATION craftos_identity_owner; GRANT USAGE ON SCHEMA identity TO craftos_host_runtime; SET ROLE craftos_identity_owner;");
        await db.Database.MigrateAsync("20261223145500_AdministrativeDisplayNames", ct);
        await Role("RESET ROLE; SET ROLE craftos_host_runtime");
        var admin = Guid.NewGuid();
        var peer = Guid.NewGuid();
        var registry = new AccountRegistry(db);
        Require(await registry.AcceptDevelopmentAccount(admin, [admin, peer], ct), "actual synthetic development accounts provisioned");
        var adminActor = new Actor(admin, true, AccessKind.Development, Guid.Empty, null);
        var users = new UserService(db, adminActor);
        var adminSessions = new SessionService(db, adminActor);
        var keys = new EphemeralDataProtectionProvider();
        var hasher = new PasswordHasher<string>();
        var proof = new FactorProof(db, keys, hasher);
        var signin = new SignInService(db, hasher, proof);
        var legacy = await users.Create("generation.legacy", "Test Legacy", ct);
        var phrase = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var code = await adminSessions.IssueActivation(legacy.Id, ct);
        var old = await signin.Activate(code.Code, phrase, "Synthetic", ct);
        var oldActor = Actor.Personal(legacy.Id, old);
        Require((await signin.Authenticate(old.Access, ct))?.AccessId == old.SessionId, "actual legacy activation and personal auth before schema");
        await Role("RESET ROLE; SET ROLE craftos_identity_owner");
        await db.Database.MigrateAsync("20261223161000_PersonalSessionGenerations", ct);
        Assert.Equal(new[] { "20261223211000_PeriodTransferVoteProof", "20261230132000_PermissionVersionGuard" },
            (await db.Database.GetPendingMigrationsAsync(ct)).ToArray());
        Require(!db.Database.HasPendingModelChanges(), "SQL-only generation migration leaves EF model consistent");
        Require(await Bool("SELECT identity.personal_session_generation_grants_ok()"), "actual generation readiness contract");
        await Role("RESET ROLE");
        Require(await Count("SELECT count(*) FROM identity.personal_session_generation") == 0, "no legacy generation backfill");
        await Role("SET ROLE craftos_identity_owner");
        await db.Database.MigrateAsync("20261223145500_AdministrativeDisplayNames", ct);
        Require(await Bool("SELECT to_regclass('identity.personal_session_generation') IS NULL"), "conditional Down succeeds only on empty history");
        await db.Database.MigrateAsync("20261223161000_PersonalSessionGenerations", ct);
        Require(await Bool("SELECT identity.personal_session_generation_grants_ok()"), "fresh remigration exact readiness");
        await Role("RESET ROLE; SET ROLE craftos_host_runtime");
        Require((await signin.Authenticate(old.Access, ct))?.AccessId == old.SessionId, "legacy personal auth lifetime unchanged after migration");
        Require(await OwnTransferSessionGeneration.Read(db, oldActor, ct) == null, "legacy own capture absent fail closed");
        var renewed = await new SessionService(db, oldActor).Renew(ct);
        var actor = Actor.Personal(legacy.Id, renewed);
        Require(renewed.SessionId == old.SessionId && renewed.AbsoluteEnd == old.AbsoluteEnd && await signin.Authenticate(old.Access, ct) == null, "actual legacy explicit renewal preserves ID/deadline and retires old credential");
        var first = await OwnTransferSessionGeneration.Read(db, actor, ct);
        Require(first is not null && first.SessionId == renewed.SessionId && first.ExpiresAt == renewed.ExpiresAt && first.AbsoluteEnd == renewed.AbsoluteEnd, "actual own digest capture exact after rotation");
        async Task Denied(Actor a, string label) { try { await OwnTransferSessionGeneration.Read(db, a, ct); throw new InvalidOperationException(label); } catch (AccountException) { Console.WriteLine("ok - " + label); } }
        await Denied(oldActor, "old digest cannot capture renewed generation");
        await Denied(adminActor, "development actor cannot capture personal generation");
        await Denied(actor with { Kind = AccessKind.ApiToken }, "API actor cannot capture personal generation");
        var second = await signin.SignIn(legacy.Handle, phrase, "Second", null, ct);
        var secondActor = Actor.Personal(legacy.Id, second);
        var secondGeneration = await OwnTransferSessionGeneration.Read(db, secondActor, ct);
        Require(secondGeneration is not null && secondGeneration.GenerationId != first!.GenerationId, "actual second password login new opaque generation");
        await Role("RESET ROLE");
        Require(await Count($"SELECT count(*) FROM identity.personal_session_generation WHERE account_id='{legacy.Id}' AND ended_at IS NULL") == 2, "two actual active source generations");
        await Role("SET ROLE craftos_host_runtime");
        var tenant = Guid.NewGuid();
        var member = Guid.NewGuid();
        var token = await new SessionService(db, actor).IssueToken(tenant, member, "Synthetic", 1, ct);
        var rotated = await new SessionService(db, actor).RotateToken(tenant, member, token.Token.Id, ct);
        await new SessionService(db, actor).RevokeToken(tenant, member, token.Token.Id, ct);
        Require(await signin.Authenticate(rotated.Secret, ct) == null, "actual API rotation and revocation unchanged");
        await Role("RESET ROLE");
        Require(await Count($"SELECT count(*) FROM identity.personal_session_generation WHERE session_id='{token.Token.Id}'") == 0, "tenant API grant excluded from generation table");
        await Role("SET ROLE craftos_host_runtime");
        // Actual rollback of a credential rotation if its audited transaction fails.
        await Role("RESET ROLE; ALTER TABLE identity.access_audit ADD CONSTRAINT test_generation_rollback CHECK (action<>'session.renewed') NOT VALID; SET ROLE craftos_host_runtime");
        try { await new SessionService(db, actor).Renew(ct); throw new InvalidOperationException("expected audit rollback"); }
        catch (DbUpdateException) { }
        await Role("RESET ROLE; ALTER TABLE identity.access_audit DROP CONSTRAINT test_generation_rollback; SET ROLE craftos_host_runtime");
        Require((await OwnTransferSessionGeneration.Read(db, actor, ct))?.GenerationId == first!.GenerationId, "actual failed audit rolls source credential and generation back atomically");
        var rotatedPersonal = await new SessionService(db, actor).Renew(ct);
        actor = Actor.Personal(legacy.Id, rotatedPersonal);
        var current = await OwnTransferSessionGeneration.Read(db, actor, ct);
        Require(current is not null && current.GenerationId != first.GenerationId, "actual normal renewal new generation");
        await Role("RESET ROLE");
        Require(await Bool($"SELECT end_kind='Rotated' AND ended_at IS NOT NULL FROM identity.personal_session_generation WHERE generation_id='{first.GenerationId}'"), "actual previous credential generation retained terminal rotated");
        await Role("SET ROLE craftos_host_runtime");
        await new SessionService(db, actor).Revoke(second.SessionId, ct);
        await Denied(secondActor, "actual retired other device denied capture");
        await Role("RESET ROLE");
        Require(await Bool($"SELECT end_kind='Revoked' FROM identity.personal_session_generation WHERE generation_id='{secondGeneration!.GenerationId}'"), "actual logout/revoke marks exact prior generation terminal");
        // Existing privileges deliberately permit no general reads even for admin.
        await Role("SET ROLE craftos_host_runtime");
        Require(await Count("SELECT count(*) FROM identity.personal_session_generation") == 0, "no implicit own or foreign generation list");
        await using (var tx = await conn.BeginTransactionAsync(ct))
        {
            await Role($"SET LOCAL craftos.actor_id='{admin}'; SET LOCAL craftos.user_admin='yes'; SET LOCAL craftos.generation_operation='identity.period_transfer_capture'; SET LOCAL craftos.generation_capture_session='{rotatedPersonal.SessionId}'");
            Require(await Count("SELECT count(*) FROM identity.personal_session_generation") == 0, "administrator cannot read other person's generation");
            await tx.RollbackAsync(ct);
        }
        await using (var tx = await conn.BeginTransactionAsync(ct))
        {
            await Role($"SET LOCAL craftos.actor_id='{legacy.Id}'; SET LOCAL craftos.generation_operation='identity.period_transfer_capture'; SET LOCAL craftos.generation_capture_session='{rotatedPersonal.SessionId}'");
            Require(await Count("SELECT count(*) FROM identity.personal_session_generation") == 1, "own exact selected current row only, old history not disclosed");
            await tx.RollbackAsync(ct);
        }
        foreach (var sql in new[] { $"UPDATE identity.personal_session_generation SET ended_at=clock_timestamp(),end_kind='Revoked' WHERE generation_id='{current!.GenerationId}'", $"INSERT INTO identity.personal_session_generation(account_id,session_id,generation_id,generated_at,expires_at,absolute_end) SELECT '{legacy.Id}','{rotatedPersonal.SessionId}',gen_random_uuid(),clock_timestamp(),expires_at,absolute_end FROM identity.personal_session_generation WHERE generation_id='{current!.GenerationId}'", "DELETE FROM identity.personal_session_generation" })
        {
            await using var tx = await conn.BeginTransactionAsync(ct);
            await Role($"SET LOCAL craftos.actor_id='{legacy.Id}'; SET LOCAL craftos.generation_operation='identity.period_transfer_capture'; SET LOCAL craftos.generation_capture_session='{rotatedPersonal.SessionId}'; SET LOCAL craftos.generation_write_account='{legacy.Id}'; SET LOCAL craftos.generation_write_session='{rotatedPersonal.SessionId}'");
            try
            {
                await using var q = new NpgsqlCommand(sql, conn, tx);
                var count = await q.ExecuteNonQueryAsync(ct);
                Require(count == 0, "forged generation write cannot change any row");
            }
            catch (PostgresException e) { Require(e.SqlState is "42501" or "23505", "direct generation mutation denied"); }
            await tx.RollbackAsync(ct);
        }
        await Role("RESET ROLE");
        Require(await Bool("SELECT identity.personal_session_generation_grants_ok()"), "readiness remains valid after denied raw attempts");
        await Role("SET ROLE craftos_identity_owner");
        Require(await Count("SELECT count(*) FROM identity.personal_session_generation") == 0, "schema owner cannot bypass FORCE RLS");
        await Role("RESET ROLE; GRANT DELETE ON identity.personal_session_generation TO craftos_host_runtime");
        Require(!await Bool("SELECT identity.personal_session_generation_grants_ok()"), "extra write privilege makes exact readiness unhealthy");
        await Role("REVOKE DELETE ON identity.personal_session_generation FROM craftos_host_runtime; ALTER TABLE identity.access_grant DISABLE TRIGGER personal_session_generation_sync");
        Require(!await Bool("SELECT identity.personal_session_generation_grants_ok()"), "disabled lifecycle trigger makes readiness unhealthy");
        await Role("ALTER TABLE identity.access_grant ENABLE TRIGGER personal_session_generation_sync; CREATE POLICY unexpected_generation_read ON identity.personal_session_generation FOR SELECT TO craftos_host_runtime USING(true)");
        Require(!await Bool("SELECT identity.personal_session_generation_grants_ok()"), "additional read policy makes readiness unhealthy");
        await Role("DROP POLICY unexpected_generation_read ON identity.personal_session_generation");
        Require(await Bool("SELECT identity.personal_session_generation_grants_ok()"), "restored exact readiness after drift removal");
        await Role("CREATE ROLE craftos_generation_extra NOLOGIN; GRANT SELECT ON identity.personal_session_generation TO craftos_generation_extra");
        Require(!await Bool("SELECT identity.personal_session_generation_grants_ok()"), "extra module role table grant makes readiness unhealthy");
        await Role("REVOKE SELECT ON identity.personal_session_generation FROM craftos_generation_extra; GRANT SELECT(generation_id) ON identity.personal_session_generation TO craftos_generation_extra");
        Require(!await Bool("SELECT identity.personal_session_generation_grants_ok()"), "extra module role column grant makes readiness unhealthy");
        await Role("REVOKE SELECT(generation_id) ON identity.personal_session_generation FROM craftos_generation_extra; GRANT EXECUTE ON FUNCTION identity.sync_personal_session_generation() TO craftos_generation_extra");
        Require(!await Bool("SELECT identity.personal_session_generation_grants_ok()"), "extra module role trigger execution grant makes readiness unhealthy");
        await Role("REVOKE EXECUTE ON FUNCTION identity.sync_personal_session_generation() FROM craftos_generation_extra; DROP ROLE craftos_generation_extra");
        Require(await Bool("SELECT identity.personal_session_generation_grants_ok()"), "readiness recovers after all extra role grants removed");
        await Role("SET ROLE craftos_host_runtime");
        // Actual source renewal waits at generation trigger after taking its account row.
        var beforeRace = await OwnTransferSessionGeneration.Read(db, actor, ct);
        Require(beforeRace is not null, "actual pre-lock own capture");
        var raceActor = actor;
        await using (var locker = new NpgsqlConnection(builder.ConnectionString))
        {
            await locker.OpenAsync(ct);
            await using var lockTx = await locker.BeginTransactionAsync(ct);
            await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock_shared(hashtext('craftos.transfer_session_generation'),hashtext(@account))", locker, lockTx))
            {
                lockCmd.Parameters.AddWithValue("account", legacy.Id.ToString("N"));
                await lockCmd.ExecuteNonQueryAsync(ct);
            }
            var writer = Task.Run(async () =>
            {
                await using var writeConn = new NpgsqlConnection(builder.ConnectionString);
                await writeConn.OpenAsync(ct);
                await using (var role = new NpgsqlCommand("SET ROLE craftos_host_runtime", writeConn)) await role.ExecuteNonQueryAsync(ct);
                var writeOptions = new DbContextOptionsBuilder<IdentityDbContext>(); IdentityDbContext.Configure(writeOptions, writeConn);
                await using var writeDb = new IdentityDbContext(writeOptions.Options);
                return await new SessionService(writeDb, raceActor).Renew(ct);
            });
            await Role("RESET ROLE");
            var deadline = DateTime.UtcNow.AddSeconds(8); bool waited = false;
            while (DateTime.UtcNow < deadline) { if (await Count("SELECT count(*) FROM pg_locks WHERE locktype='advisory' AND mode='ExclusiveLock' AND NOT granted") > 0) { waited = true; break; } await Task.Delay(40, ct); }
            try
            {
                Require(waited && !writer.IsCompleted, "actual source renewal queues at generation trigger while shared lock held");
                Require(await Bool($"SELECT ended_at IS NULL FROM identity.personal_session_generation WHERE generation_id='{beforeRace!.GenerationId}'"), "actual locked generation stays current until reader linearization");
            }
            finally { await lockTx.CommitAsync(ct); }
            var afterRace = await writer.WaitAsync(TimeSpan.FromSeconds(12), ct);
            actor = Actor.Personal(legacy.Id, afterRace);
            Require(await Bool($"SELECT end_kind='Rotated' FROM identity.personal_session_generation WHERE generation_id='{beforeRace!.GenerationId}'"), "actual writer commits terminal rotation after lock release");
            await Role("SET ROLE craftos_host_runtime");
            current = await OwnTransferSessionGeneration.Read(db, actor, ct);
            Require(current is not null && current.GenerationId != beforeRace.GenerationId, "actual fresh generation captured after queued renewal");
        }
        // Real TOTP source paths. Existing current surviving session stays unchanged.
        var third = await signin.SignIn(legacy.Handle, phrase, "Third", null, ct);
        var thirdGeneration = await OwnTransferSessionGeneration.Read(db, Actor.Personal(legacy.Id, third), ct);
        var factors = new FactorService(db, actor, proof, new PasskeySite(null, true));
        var setup = await factors.StartTotp(phrase, ct);
        var key = Base32Encoding.ToBytes(setup.Key);
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 30 >= 28) await Task.Delay(2100, ct);
        var totp = new Totp(key);
        var recovery = await factors.EnableTotp(setup.State, totp.ComputeTotp(DateTime.UtcNow.AddSeconds(-30)), ct);
        Require((await OwnTransferSessionGeneration.Read(db, actor, ct))?.GenerationId == current!.GenerationId, "actual TOTP enrollment preserves surviving current generation");
        await Role("RESET ROLE");
        Require(await Bool($"SELECT end_kind='Revoked' FROM identity.personal_session_generation WHERE generation_id='{thirdGeneration!.GenerationId}'"), "actual TOTP enrollment retires other personal generation");
        await Role("SET ROLE craftos_host_runtime");
        await factors.DisableTotp(phrase, totp.ComputeTotp(DateTime.UtcNow), ct);
        Require((await OwnTransferSessionGeneration.Read(db, actor, ct))?.GenerationId == current.GenerationId, "actual TOTP disable preserves surviving current generation");
        CryptographicOperations.ZeroMemory(key);
        var fourth = await signin.SignIn(legacy.Handle, phrase, "Fourth", null, ct);
        var fourthGeneration = await OwnTransferSessionGeneration.Read(db, Actor.Personal(legacy.Id, fourth), ct);
        var again = await factors.StartTotp(phrase, ct);
        var againKey = Base32Encoding.ToBytes(again.Key);
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 30 >= 28) await Task.Delay(2100, ct);
        var againTotp = new Totp(againKey);
        var againRecovery = await factors.EnableTotp(again.State, againTotp.ComputeTotp(DateTime.UtcNow.AddSeconds(-30)), ct);
        var fifth = await signin.SignIn(legacy.Handle, phrase, "Fifth", againTotp.ComputeTotp(DateTime.UtcNow), ct);
        var fifthGeneration = await OwnTransferSessionGeneration.Read(db, Actor.Personal(legacy.Id, fifth), ct);
        await factors.Recover(legacy.Handle, phrase, againRecovery.Code, ct);
        await Role("RESET ROLE");
        Require(await Bool($"SELECT bool_and(end_kind='Revoked') FROM identity.personal_session_generation WHERE generation_id IN ('{current.GenerationId}','{fourthGeneration!.GenerationId}','{fifthGeneration!.GenerationId}')"), "actual factor recovery retains all exact terminal generations");
        CryptographicOperations.ZeroMemory(againKey);
        await Role("SET ROLE craftos_host_runtime");
        var final = await signin.SignIn(legacy.Handle, phrase, "Final", null, ct);
        actor = Actor.Personal(legacy.Id, final);
        current = await OwnTransferSessionGeneration.Read(db, actor, ct);
        Require(current is not null, "fresh actual login after factor recovery has fresh generation");

        // Deliberately model an unsupported expiry-only modification under the
        // existing trusted source SQL context. Do not change auth semantics or
        // pretend this supplies a rotation/revocation witness.
        var anomaly = await signin.SignIn(legacy.Handle, phrase, "Expiry-only fixture", null, ct);
        var anomalyActor = Actor.Personal(legacy.Id, anomaly);
        var anomalyGeneration = await OwnTransferSessionGeneration.Read(db, anomalyActor, ct);
        await using (var tx = await conn.BeginTransactionAsync(ct))
        {
            await Role($"SET LOCAL craftos.actor_id='{legacy.Id}'; UPDATE identity.access_grant SET expires_at=expires_at-interval '1 second' WHERE id='{anomaly.SessionId}'");
            await tx.CommitAsync(ct);
        }
        Require((await signin.Authenticate(anomaly.Access, ct))?.AccessId == anomaly.SessionId
            && await OwnTransferSessionGeneration.Read(db, anomalyActor, ct) == null,
            "expiry-only anomaly preserves ordinary authentication but cannot supply a current transfer generation");
        await Role("RESET ROLE");
        Require(await Bool($"SELECT end_kind='Invalidated' FROM identity.personal_session_generation WHERE generation_id='{anomalyGeneration!.GenerationId}'"),
            "expiry-only anomaly retains indeterminate terminal marker, not actual rotation/revocation");
        await Role("SET ROLE craftos_host_runtime");
        var anomalyRenewed = await new SessionService(db, anomalyActor).Renew(ct);
        var freshAnomalyGeneration = await OwnTransferSessionGeneration.Read(db, Actor.Personal(legacy.Id, anomalyRenewed), ct);
        Require(freshAnomalyGeneration is not null && freshAnomalyGeneration.GenerationId != anomalyGeneration.GenerationId,
            "actual explicit renewal can establish a fresh generation after an indeterminate anomaly");

        // Only a synthetic schema-valid passkey record is seeded. The real
        // removal service/password check and resulting source revocation are
        // exercised; no WebAuthn assertion or real authenticator is claimed.
        var removalPeer = await signin.SignIn(legacy.Handle, phrase, "Removal peer", null, ct);
        var removalGeneration = await OwnTransferSessionGeneration.Read(db, Actor.Personal(legacy.Id, removalPeer), ct);
        var credential = RandomNumberGenerator.GetBytes(16);
        var passkeyId = Guid.NewGuid();
        await Role("RESET ROLE");
        db.Add(new Passkey(passkeyId, legacy.Id, "Synthetic removal fixture", credential,
            Convert.ToHexString(SHA256.HashData(credential)), RandomNumberGenerator.GetBytes(32), [1], 0, DateTime.UtcNow));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        await Role("SET ROLE craftos_host_runtime");
        var removal = new FactorService(db, actor, proof, new PasskeySite(null, true));
        await removal.RemovePasskey(passkeyId, phrase, null, ct);
        Require((await OwnTransferSessionGeneration.Read(db, actor, ct))?.GenerationId == current!.GenerationId,
            "actual passkey removal preserves surviving current generation");
        await Role("RESET ROLE");
        Require(await Bool($"SELECT end_kind='Revoked' FROM identity.personal_session_generation WHERE generation_id='{removalGeneration!.GenerationId}'"),
            "actual passkey removal retires other personal generation");
        await Role("SET ROLE craftos_host_runtime");

        // Existing real PrivacyService proof/snapshot/erasure and SQL purge,
        // with only its external Tenancy-directory port supplied by a synthetic
        // exact membership. Personal lifetime/generation remains unchanged.
        var privacyTenant = Guid.NewGuid();
        var privacyMember = Guid.NewGuid();
        var privacySessions = new SessionService(db, actor);
        var eraseToken = await privacySessions.IssueToken(privacyTenant, privacyMember, "Erase fixture", 1, ct);
        var otherToken = await privacySessions.IssueToken(Guid.NewGuid(), Guid.NewGuid(), "Other fixture", 1, ct);
        var privacy = new PrivacyService(db, actor, proof, new DirectoryFixture(privacyTenant, privacyMember));
        var disclosure = await privacy.Disclose(privacyTenant, "tenant-and-profile", phrase, null, ct);
        var erasure = await privacy.Erase(privacyTenant, "tenant-and-profile", disclosure.Ticket, true, ct);
        Require(erasure.Removed == 1 && erasure.ProfileReset && await signin.Authenticate(eraseToken.Secret, ct) == null
            && (await signin.Authenticate(otherToken.Secret, ct))?.Kind == AccessKind.ApiToken,
            "actual privacy erasure purges only selected tenant API token");
        Require((await OwnTransferSessionGeneration.Read(db, actor, ct))?.GenerationId == current.GenerationId,
            "actual privacy profile reset and token purge leave personal generation unchanged");
        await Role("RESET ROLE");
        Require(await Count($"SELECT count(*) FROM identity.access_grant WHERE id='{eraseToken.Token.Id}'") == 0
            && await Count($"SELECT count(*) FROM identity.personal_session_generation WHERE session_id IN ('{eraseToken.Token.Id}','{otherToken.Token.Id}')") == 0,
            "actual tenant API purge remains physically possible and never creates generations");
        await Role("SET ROLE craftos_host_runtime");
        var profile = await new UserService(db, actor).ReadProfile(ct);
        var suspended = await users.Update(legacy.Id, profile.Account.Revision, profile.Account.DisplayName, false, ct);
        await Denied(actor, "actual suspension invalidates captured personal session");
        await users.Update(legacy.Id, suspended.Revision, profile.Account.DisplayName, true, ct);
        await Denied(actor, "reactivation cannot revive prior personal generation");
        await Role("RESET ROLE");
        Require(await Bool($"SELECT end_kind='Revoked' FROM identity.personal_session_generation WHERE generation_id='{current!.GenerationId}'"), "actual admin bulk suspension marks exact current generation terminal");
        await Role("SET ROLE craftos_identity_owner");
        try { await db.Database.MigrateAsync("20261223145500_AdministrativeDisplayNames", ct); throw new InvalidOperationException("historical Down unexpectedly accepted"); } catch (PostgresException e) { Require(e.SqlState == "0A000", "conditional Down refuses historical generation removal"); }
        Require(await Bool("SELECT identity.personal_session_generation_grants_ok()"), "history refusal rolls back transient owner policy");
        await Role("RESET ROLE");
        Require(await Count("SELECT count(*) FROM identity.personal_session_generation") >= 3, "history retained after refused Down");
    }

    // The combined private bridge fixture has already run the actual period
    // delivery writer in this disposable database (including the runtime role).
    // Provision two distinct actual personal generations through existing
    // Identity services, not by inserting synthetic generation rows.
    internal static async Task<(PeriodTransferProofBridgeChecks.Generation Prior,
        PeriodTransferProofBridgeChecks.Generation Actor)> PrepareBridgeAsync(string connectionString,
        CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        var options = new DbContextOptionsBuilder<IdentityDbContext>();
        IdentityDbContext.Configure(options, conn);
        await using var db = new IdentityDbContext(options.Options);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE ROLE craftos_identity_owner NOLOGIN NOINHERIT;
            CREATE ROLE craftos_host_migrator NOLOGIN NOINHERIT;
            GRANT craftos_identity_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
            CREATE SCHEMA identity AUTHORIZATION craftos_identity_owner;
            ALTER DEFAULT PRIVILEGES FOR ROLE craftos_identity_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
            GRANT USAGE ON SCHEMA identity TO craftos_host_runtime;
            SET ROLE craftos_identity_owner;
            """, ct);
        await db.Database.MigrateAsync("20261223161000_PersonalSessionGenerations", ct);
        await db.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_host_runtime", ct);
        var admin = Guid.NewGuid();
        var peer = Guid.NewGuid();
        Assert.True(await new AccountRegistry(db).AcceptDevelopmentAccount(admin, [admin, peer], ct));
        var adminActor = new Actor(admin, true, AccessKind.Development, Guid.Empty, null);
        var users = new UserService(db, adminActor);
        var sessions = new SessionService(db, adminActor);
        var hasher = new PasswordHasher<string>();
        var signin = new SignInService(db, hasher, new FactorProof(db, new EphemeralDataProtectionProvider(), hasher));

        async Task<PeriodTransferProofBridgeChecks.Generation> Personal(string handle)
        {
            var account = await users.Create(handle, "Synthetic bridge fixture", ct);
            var phrase = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            var activation = await sessions.IssueActivation(account.Id, ct);
            var login = await signin.Activate(activation.Code, phrase, "Synthetic", ct);
            var actual = await OwnTransferSessionGeneration.Read(db, Actor.Personal(account.Id, login), ct);
            Assert.NotNull(actual);
            Assert.Equal((account.Id, login.SessionId), (actual.AccountId, actual.SessionId));
            return new(account.Id, login.SessionId, actual.GenerationId);
        }

        var prior = await Personal("bridge.prior");
        var actor = await Personal("bridge.actor");
        await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        return (prior, actor);
    }

    // Also called against a fresh restored DB using the same actual roles.
    // Return only a deterministic content digest; never credential material.
    internal static async Task<string> SnapshotAsync(string connectionString, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var query = new NpgsqlCommand("""
            SELECT count(*)::text || '|' || coalesce(encode(sha256(convert_to(string_agg(to_jsonb(g)::text,
                '' ORDER BY account_id,session_id,generation_id),'UTF8')),'hex'),'')
            FROM identity.personal_session_generation g
            """, connection);
        var snapshot = (string)(await query.ExecuteScalarAsync(ct))!;
        Assert.True(int.Parse(snapshot.Split('|')[0], System.Globalization.CultureInfo.InvariantCulture) > 0);
        await using (var ready = new NpgsqlCommand("SELECT identity.personal_session_generation_grants_ok()", connection))
            Assert.Equal(true, await ready.ExecuteScalarAsync(ct));
        foreach (var role in new[] { "SET ROLE craftos_host_runtime", "SET ROLE craftos_identity_owner" })
        {
            await using (var selectRole = new NpgsqlCommand(role, connection)) await selectRole.ExecuteNonQueryAsync(ct);
            await using (var denied = new NpgsqlCommand("SELECT count(*) FROM identity.personal_session_generation", connection))
                Assert.Equal(0L, await denied.ExecuteScalarAsync(ct));
            await using (var reset = new NpgsqlCommand("RESET ROLE", connection)) await reset.ExecuteNonQueryAsync(ct);
        }
        return snapshot;
    }

    private sealed class DirectoryFixture(Guid tenant, Guid membership) : IPrivacyDirectory
    {
        public Task<T> WithSubject<T>(Guid tenantId, Func<PrivacyMembership, Task<T>> read, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (tenantId != tenant) throw new AccountException(AccountError.Forbidden);
            return read(new(tenant, "Synthetic tenant", membership, false, []));
        }
    }

    private sealed record Actor(Guid UserId, bool CanManageUsers, AccessKind Kind, Guid AccessId, string? AccessDigest) : ILoginActor { public static Actor Personal(Guid id, SignedIn s) => new(id, false, AccessKind.Session, s.SessionId, AccessKeys.Digest(s.Access)); }

}
