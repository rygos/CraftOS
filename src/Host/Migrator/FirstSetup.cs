using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CraftOS.Host.Persistence;
using CraftOS.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CraftOS.Host.Migrator;

// A future verified installer must independently authorize a NEW installation.
// This executable does not issue that approval, start a DB or release its runtime.
internal sealed class FirstSetup : IDisposable
{
    private sealed record Decision(string Purpose, Guid InstallationId, Guid DecisionId, Guid OperatorId,
        Guid UserId, string Handle, string DisplayName, string CaSha256, long ServerId, long DatabaseOid, long PostmasterMicros,
        DateTime ExpiresAt);

    private readonly Decision decision;
    private readonly FirstAccount first;
    private readonly string witness;
    private readonly X509Certificate2 certificate;
    private readonly NpgsqlConnectionStringBuilder settings;
    internal NpgsqlDataSource OpenSource() =>
        new NpgsqlDataSourceBuilder(settings.ConnectionString).UseRootCertificate(certificate).Build();
    public void Dispose() => certificate.Dispose();

    internal FirstSetup()
    {
        OperatorChannel.RequireTerminal();
        if (Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") != "Production" ||
            Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") is not (null or "Production") ||
            Environment.GetEnvironmentVariables().Keys.Cast<string>().Any(key => key.StartsWith("PG", StringComparison.Ordinal)) ||
            new[] { "CRAFTOS_DEV_ACCOUNTS", "CRAFTOS_DB_RUNTIME_FILE", "SSH_CONNECTION", "SSH_CLIENT", "SSH_TTY", "SSLKEYLOGFILE" }
                .Any(key => Environment.GetEnvironmentVariable(key) is not null))
            throw new InvalidOperationException();
        var input = OperatorChannel.ReadPrivate("CRAFTOS_FIRST_ADMIN_FILE");
        decision = JsonSerializer.Deserialize<Decision>(input, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true
        }) ?? throw new InvalidOperationException();
        if (decision.Purpose != "craftos.first-admin.v1" || decision.ExpiresAt.Kind != DateTimeKind.Utc ||
            decision.ExpiresAt <= DateTime.UtcNow || decision.ExpiresAt > DateTime.UtcNow.AddMinutes(5))
            throw new InvalidOperationException();
        first = new FirstAccount(decision.InstallationId, decision.DecisionId, decision.OperatorId,
            decision.UserId, decision.Handle, decision.DisplayName);
        witness = "craftos_first_" + Convert.ToHexStringLower(SHA256.HashData(input))[..48];

        var bytes = OperatorChannel.ReadPrivate("CRAFTOS_DB_MIGRATION_FILE");
        try { settings = DatabaseAccess.Parse(new UTF8Encoding(false, true).GetString(bytes).Trim(), DatabaseAccess.MigrationRole); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        if (settings.Database != "craftos" || settings.SslMode != SslMode.VerifyFull ||
            !System.Net.IPAddress.TryParse(settings.Host, out var address) || !System.Net.IPAddress.IsLoopback(address))
            throw new InvalidOperationException();
        // Pin the exact bytes authenticated by the decision and use that certificate
        // in memory. Do not let the driver reopen a substituted trust path.
        var pem = OperatorChannel.ReadPath(settings.RootCertificate);
        if (Convert.ToHexStringLower(SHA256.HashData(pem)) != decision.CaSha256) throw new InvalidOperationException();
        certificate = X509Certificate2.CreateFromPem(new UTF8Encoding(false, true).GetString(pem));
        settings.RootCertificate = null;
    }

    // Only the external bootstrap authority can create this temporary marker.
    // It must precede every schema and owner in the SAME original transaction.
    // ACL changes alone can refresh xmin on an old schema, never its original OID.
    internal async Task RequireApproval(DbContext db, bool pristine)
    {
        string[] schemas = ["craftos_host", "tenancy", "identity", "crm", "catalog", "documents", "assets", "projects",
            "sales", "billing", "inventory", "purchasing", "scheduling", "personnel", "time_tracking", "payroll",
            "communication", "portal"];
        if (!await db.Database.SqlQuery<bool>($"""
            SELECT count(*) = 1 AS "Value"
            FROM pg_catalog.pg_class m
            JOIN pg_catalog.pg_locks l ON l.relation = m.oid AND l.locktype = 'relation'
                AND l.mode = 'AccessShareLock' AND l.granted
            JOIN pg_catalog.pg_database d ON d.oid = l.database AND d.datname = current_database()
            JOIN pg_catalog.pg_stat_activity a ON a.pid = l.pid AND a.datid = d.oid AND a.usesysid = d.datdba
            JOIN pg_catalog.pg_roles r ON r.oid = a.usesysid AND r.rolsuper AND r.rolcanlogin
            WHERE m.relname = {witness} AND m.relkind = 'r' AND m.relpersistence = 't'
              AND m.relowner = d.datdba AND pg_catalog.pg_is_other_temp_schema(m.relnamespace)
              AND NOT pg_catalog.pg_is_in_recovery() AND pg_catalog.pg_last_wal_replay_lsn() IS NULL
              AND (pg_catalog.pg_control_system()).system_identifier = {decision.ServerId}
              AND d.oid::bigint = {decision.DatabaseOid}
              AND (extract(epoch FROM pg_catalog.pg_postmaster_start_time()) * 1000000)::bigint = {decision.PostmasterMicros}
              AND {decision.ExpiresAt} > clock_timestamp() AND {decision.ExpiresAt} <= clock_timestamp() + interval '5 minutes'
              AND NOT pg_catalog.has_database_privilege('craftos_host_runtime', current_database(), 'CONNECT,CREATE,TEMP')
              AND NOT EXISTS (SELECT FROM pg_stat_activity s WHERE s.datid = d.oid AND s.pid <> a.pid
                  AND s.usesysid IS NOT NULL AND s.usesysid <> 'craftos_host_migrator'::regrole)
              AND (SELECT count(*) FROM pg_namespace n JOIN pg_roles o ON o.oid = n.nspowner
                   WHERE n.nspname::text = ANY({schemas}) AND n.oid > m.oid AND o.oid > m.oid
                     AND n.xmin = m.xmin AND NOT o.rolcanlogin AND NOT o.rolsuper AND NOT o.rolbypassrls
                     AND o.rolname::text = CASE WHEN n.nspname = 'craftos_host' THEN 'craftos_host_owner'
                         ELSE 'craftos_' || n.nspname || '_owner' END) = {schemas.Length}
              AND NOT EXISTS (SELECT FROM pg_namespace n WHERE n.nspname !~ '^pg_' AND n.nspname NOT IN ('information_schema','public')
                  AND n.nspname::text <> ALL({schemas}))
              AND (NOT {pristine} OR (
                  NOT EXISTS (SELECT FROM pg_largeobject_metadata)
                  AND NOT EXISTS (SELECT FROM pg_event_trigger)
                  AND NOT EXISTS (SELECT FROM pg_extension WHERE extname <> 'plpgsql')
                  AND NOT EXISTS (SELECT FROM pg_foreign_server)
                  AND NOT EXISTS (SELECT FROM pg_publication)
                  AND NOT EXISTS (SELECT FROM pg_subscription WHERE subdbid = d.oid)
                  AND NOT EXISTS (SELECT FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                      WHERE n.nspname !~ '^pg_' AND n.nspname <> 'information_schema')
                  AND NOT EXISTS (SELECT FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                      WHERE n.nspname !~ '^pg_' AND n.nspname <> 'information_schema')
                  AND NOT EXISTS (SELECT FROM pg_type t JOIN pg_namespace n ON n.oid = t.typnamespace
                      WHERE n.nspname !~ '^pg_' AND n.nspname <> 'information_schema')
              ))
            """).SingleAsync()) throw new InvalidOperationException();
    }

    internal async Task Complete(IdentityDbContext db)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("RESET ROLE; SET LOCAL ROLE craftos_identity_owner;", ct);
        await RequireApproval(db, false);
        var activation = await first.Claim(db, ct);
        await RequireApproval(db, false);
        OperatorChannel.RequireTerminal();
        await tx.CommitAsync(ct);
        // No recovery of a lost response and no second delivery.
        OperatorChannel.Deliver(activation.Code, activation.ExpiresAt);
    }
}
