using System.Net;
using System.Net.Sockets;
using Docker.DotNet;
using Docker.DotNet.Models;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

public sealed partial class ReferenceMigrationTests
{
    // Same immutable image as the P00-06 dev stack (infrastructure/docker/compose.dev.yaml).
    private const string Image = "docker.io/library/postgres@sha256:64c8b0d31e4ab6ea665e8426ea406a94bf52de3c05b3a4a8bf713704eefa9328";
    private const string SocketDirectory = "/var/run/postgresql";
    private const string SqlDirectory = "/craftos-probe";
    private const string PortKey = "5432/tcp";
    private const string Loopback = "127.0.0.1";

    [Fact]
    public async Task AppliedReferenceMigrationsEnforceTenantAndCompanyIsolation()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, cancellation);
        await ApplyReferenceMigrationsAsync(database, cancellation);

        var verification = await SqlAsync(database, cancellation, "--file", $"{SqlDirectory}/verify.sql");
        RequireSuccess(verification);
        Assert.Contains("NOTICE:  ok - A1 sees only its own branch", verification.Stderr);
        Assert.Contains("NOTICE:  ok - RLS WITH CHECK rejects cross-tenant INSERT", verification.Stderr);
        Assert.Contains("NOTICE:  ok - same connection loses transaction scope after COMMIT", verification.Stderr);
        Assert.Contains("NOTICE:  ok - same connection loses transaction scope after ROLLBACK", verification.Stderr);
    }

    [Fact]
    public async Task RejectedReferenceMigrationRollsBackItsDdlWithoutUndoingCommittedMigrations()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, cancellation);
        await ApplyReferenceMigrationsAsync(database, cancellation);

        var rejected = await SqlAsync(database, cancellation, "--single-transaction", "--set", "VERBOSITY=verbose",
            "--file", $"{SqlDirectory}/failing_migration.sql");
        Assert.Equal(3, rejected.ExitCode);
        Assert.Matches(@"(?m)^psql:/craftos-probe/failing_migration\.sql:\d+: ERROR: +C0005: P0005 expected DDL rollback\r?$",
            rejected.Stderr);

        // A new psql process/connection observes the committed catalog, not session state.
        var catalog = await SqlAsync(database, cancellation, "--command", """
            SELECT pg_catalog.to_regclass('craftos_probe_org.must_roll_back') IS NULL,
                   pg_catalog.to_regclass('craftos_probe_org.branch') IS NOT NULL;
            """);
        RequireSuccess(catalog);
        Assert.Equal("t|t", catalog.Stdout.Trim());
    }

    [Fact]
    public async Task PersonalSessionGenerationsFollowActualIdentityWritersAndSurviveRestore()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await IdentityGenerationChecks.VerifyAsync(connection.ConnectionString, ct);
        var before = await IdentityGenerationChecks.SnapshotAsync(connection.ConnectionString, ct);
        // Both database and archive belong only to this disposable container.
        const string archive = "/tmp/craftos-identity-generation.dump";
        const string restored = "identity_generation_restore";
        RequireSuccess(await database.ExecAsync(["pg_dump", "-w", "-Fc", "-h", SocketDirectory,
            "-U", "postgres", "-d", connection.Database!, "-f", archive], ct));
        RequireSuccess(await SqlAsync(database, ct, "--command", "CREATE DATABASE identity_generation_restore"));
        RequireSuccess(await database.ExecAsync(["pg_restore", "-w", "--exit-on-error", "-h", SocketDirectory,
            "-U", "postgres", "-d", restored, archive], ct));
        connection.Database = restored;
        Assert.Equal(before, await IdentityGenerationChecks.SnapshotAsync(connection.ConnectionString, ct));
    }

    [Fact]
    public async Task NeutralWorkplaceHeadFollowsActualDirectoryAndSurvivesRestore()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await TransferWorkplaceHeadChecks.VerifyAsync(connection.ConnectionString, ct);
        var before = await TransferWorkplaceHeadChecks.SnapshotAsync(connection.ConnectionString, ct);
        const string archive = "/tmp/craftos-workplace-head.dump";
        const string restored = "workplace_head_restore";
        RequireSuccess(await database.ExecAsync(["pg_dump", "-w", "-Fc", "-h", SocketDirectory,
            "-U", "postgres", "-d", connection.Database!, "-f", archive], ct));
        RequireSuccess(await SqlAsync(database, ct, "--command", "CREATE DATABASE workplace_head_restore"));
        RequireSuccess(await database.ExecAsync(["pg_restore", "-w", "--exit-on-error", "-h", SocketDirectory,
            "-U", "postgres", "-d", restored, archive], ct));
        connection.Database = restored;
        Assert.Equal(before, await TransferWorkplaceHeadChecks.SnapshotAsync(connection.ConnectionString, ct));
    }

    [Fact]
    public async Task InertTransferJournalAndProofReferencesBindExactHistoricalRowsAndSurviveRestore()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        // Reuse the actual synthetic monthly delivery/approval pin fixture
        // in this same isolated database, then create real personal generations.
        await PeriodDeliveryChecks.VerifyAsync(connection.ConnectionString, ct);
        var (prior, actor) = await IdentityGenerationChecks.PrepareBridgeAsync(connection.ConnectionString, ct);
        await using (var sql = new Npgsql.NpgsqlConnection(connection.ConnectionString))
        {
            await sql.OpenAsync(ct);
            var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<CraftOS.TimeTracking.TimeTrackingDbContext>();
            CraftOS.TimeTracking.TimeTrackingDbContext.Configure(options, sql);
            await using var time = new CraftOS.TimeTracking.TimeTrackingDbContext(options.Options);
            await time.Database.ExecuteSqlRawAsync("SET ROLE craftos_time_tracking_owner", ct);
            await time.Database.MigrateAsync("20261223191000_PeriodTransferVoteJournal", ct);
            await time.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        }
        await PeriodTransferProofBridgeChecks.VerifyAfterPrerequisitesAsync(connection.ConnectionString, prior, actor, ct);
        var before = await PeriodTransferProofBridgeChecks.SnapshotAsync(connection.ConnectionString, ct);
        var journal = await PeriodTransferVoteJournalChecks.SnapshotAsync(connection.ConnectionString, ct);
        var generations = await IdentityGenerationChecks.SnapshotAsync(connection.ConnectionString, ct);
        Assert.StartsWith("2|", before, StringComparison.Ordinal);
        Assert.All(journal, value => Assert.True(int.Parse(value.Split('|')[0],
            System.Globalization.CultureInfo.InvariantCulture) > 0));
        const string archive = "/tmp/craftos-transfer-bridge.dump";
        const string restored = "transfer_bridge_restore";
        RequireSuccess(await database.ExecAsync(["pg_dump", "-w", "-Fc", "-h", SocketDirectory,
            "-U", "postgres", "-d", connection.Database!, "-f", archive], ct));
        RequireSuccess(await SqlAsync(database, ct, "--command", "CREATE DATABASE transfer_bridge_restore"));
        RequireSuccess(await database.ExecAsync(["pg_restore", "-w", "--exit-on-error", "-h", SocketDirectory,
            "-U", "postgres", "-d", restored, archive], ct));
        connection.Database = restored;
        Assert.Equal(before, await PeriodTransferProofBridgeChecks.SnapshotAsync(connection.ConnectionString, ct));
        Assert.Equal(journal, await PeriodTransferVoteJournalChecks.SnapshotAsync(connection.ConnectionString, ct));
        Assert.Equal(generations, await IdentityGenerationChecks.SnapshotAsync(connection.ConnectionString, ct));
    }

    [Fact]
    public async Task TimeTrackingMigrationPreservesCompleteShifts()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, cancellation);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await TimeTrackingChecks.VerifyAsync(connection.ConnectionString, cancellation);
    }

    [Fact]
    public async Task PeriodReceiptsAreAtomicScopedAndRepeatable()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await PeriodReceiverChecks.VerifyAsync(connection.ConnectionString, ct);
    }

    [Fact]
    public async Task PeriodUpgradeAndInterruptedDeliveryPreserveOneReceipt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await PeriodDeliveryChecks.VerifyAsync(connection.ConnectionString, ct);
    }

    [Fact]
    public async Task PeriodTransferMetadataBackfillsOnlyExistingSealsApprovalsAndReceipts()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await PeriodDeliveryChecks.VerifyBackfillAsync(connection.ConnectionString, ct);
    }

    private static (Uri Endpoint, string Run) PodmanEndpoint()
    {
        const string message = "Start these integration tests with run-podman.sh.";
        if (!OperatingSystem.IsLinux() ||
            !string.Equals(Environment.GetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED"), "true", StringComparison.OrdinalIgnoreCase) ||
            !Uri.TryCreate(Environment.GetEnvironmentVariable("DOCKER_HOST"), UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme != "unix" || endpoint.Host.Length != 0 || !Path.IsPathFullyQualified(endpoint.LocalPath) ||
            Path.GetFileName(endpoint.LocalPath) != "podman.sock")
            throw new InvalidOperationException(message);

        var directory = Path.GetDirectoryName(endpoint.LocalPath)!;
        var run = Path.GetFileName(directory);
        if (!run.StartsWith("craftos-pg.", StringComparison.Ordinal) ||
            !Directory.Exists(directory) ||
            File.GetUnixFileMode(directory) != (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute))
            throw new InvalidOperationException(message);

        return (endpoint, run);
    }

    private static PostgreSqlContainer CreateContainer(bool privateProof = false)
    {
        var (endpoint, run) = PodmanEndpoint();
        return new PostgreSqlBuilder(Image)
            .WithDockerEndpoint(endpoint)
            .WithLabel("org.craftos.test.postgresql-run", run)
            .WithPassword(Guid.NewGuid().ToString("N")) // Only for the disposable DB; psql uses peer auth.
            .WithEnvironment("LC_ALL", "C")
            .WithEnvironment("PGDATA", "/var/lib/postgresql/craftos-test")
            .WithEnvironment("POSTGRES_INITDB_ARGS", "--locale=C --encoding=UTF8 --auth-local=peer --auth-host=scram-sha-256")
            .WithResourceMapping(DirectoryPath.Of(Path.Combine(AppContext.BaseDirectory, "Sql")), DirectoryPath.Of(SqlDirectory))
            .WithCreateParameterModifier(parameters =>
            {
                parameters.User = "postgres";
                // Keep PostgreSQL's durability defaults instead of the module's speed options.
                parameters.Cmd = ["postgres", "-c", "statement_timeout=10000"];
                if (privateProof)
                    parameters.Cmd = ["postgres", "-c", "statement_timeout=10000", "-c", "log_error_verbosity=terse",
                        "-c", "log_min_error_statement=panic", "-c", "log_parameter_max_length_on_error=0"];
                var host = parameters.HostConfig ?? throw new InvalidOperationException("Missing container host configuration.");
                host.PublishAllPorts = false;
                host.PortBindings.Clear();
                // Empty host port delegates free-port selection to Podman, without a host-side race.
                host.PortBindings[PortKey] = [new PortBinding { HostIP = Loopback, HostPort = string.Empty }];
                host.CapDrop = ["ALL"];
                host.SecurityOpt = ["no-new-privileges"];
                host.Tmpfs = new Dictionary<string, string>
                {
                    ["/var/lib/postgresql"] = "rw,noexec,nosuid,nodev,size=192m,mode=1777"
                };
            })
            // PID 1 is the final postgres server, not the entrypoint's temporary initdb server.
            .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(
                ["/bin/sh", "-ec", $"test \"$(cat /proc/1/comm)\" = postgres && pg_isready -q -h {SocketDirectory} -U postgres -d postgres"],
                strategy => strategy.WithTimeout(TimeSpan.FromSeconds(60))))
            .Build();
    }

    private static async Task StartAsync(IContainer database, CancellationToken cancellation, Func<Task>? attest = null)
    {
        if (attest is not null) await attest();
        await database.StartAsync(cancellation);
        if (attest is not null) await attest();
        using var api = new DockerClientBuilder()
            .WithEndpoint(PodmanEndpoint().Endpoint)
            .Build();
        var inspection = await api.Containers.InspectContainerAsync(database.Id, cancellation);
        if (attest is not null)
        {
            Assert.Equal(database.Id, inspection.ID);
            Assert.NotNull(inspection.Config);
            Assert.NotNull(inspection.Config.Labels);
            Assert.Equal(PodmanEndpoint().Run, inspection.Config.Labels["org.craftos.test.postgresql-run"]);
            Assert.Equal(Image, inspection.Config.Image);
        }
        Assert.NotNull(inspection.NetworkSettings?.Ports);
        var port = Assert.Single(inspection.NetworkSettings.Ports);
        Assert.Equal(PortKey, port.Key);
        Assert.NotNull(port.Value);
        var binding = Assert.Single(port.Value);
        Assert.Equal(Loopback, binding.HostIP);
        Assert.True(ushort.TryParse(binding.HostPort, out var hostPort) && hostPort > 0);
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, hostPort, cancellation);

        if (attest is not null) await attest();
        var server = await SqlAsync(database, cancellation, "--command", "SHOW server_version_num;");
        RequireSuccess(server);
        Assert.Equal("180007", server.Stdout.Trim());
    }

    private static async Task ApplyReferenceMigrationsAsync(IContainer database, CancellationToken cancellation)
    {
        foreach (var script in new[] { "001_roles.sql", "002_organization.sql" })
            RequireSuccess(await SqlAsync(database, cancellation, "--single-transaction", "--file", $"{SqlDirectory}/{script}"));
    }

    private static Task<ExecResult> SqlAsync(IContainer database, CancellationToken cancellation, params string[] arguments) =>
        database.ExecAsync(["psql", "-X", "-w", "-qAt", "-h", SocketDirectory, "-U", "postgres", "-d", "postgres",
            "--set", "ON_ERROR_STOP=1", .. arguments], cancellation);

    private static void RequireSuccess(ExecResult result) => Assert.True(result.ExitCode == 0, result.Stderr);
}
