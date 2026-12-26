using System.Net;
using System.Net.Sockets;
using Docker.DotNet;
using Docker.DotNet.Models;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Testcontainers.PostgreSql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

public sealed class ReferenceMigrationTests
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

    [Fact]
    public async Task NativePortalReviewReadIsExactlyScopedStableAndHistorical()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await NativeReviewChecks.VerifyAsync(connection.ConnectionString, ct);
    }

    [Fact]
    public async Task FeedbackLinkHistoryIsInertCanonicalAndPreservesAccountRatings()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await FeedbackLinkHistoryChecks.VerifyAsync(connection.ConnectionString, ct);
    }

    [Fact]
    public async Task FeedbackDerivedReleaseGateIsInertAndFollowsExistingRevocation()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await FeedbackDerivedReleaseGateChecks.VerifyAsync(connection.ConnectionString, ct, populatedPredecessor: null);
    }

    [Fact]
    public async Task FeedbackDerivedReleaseGateRejectsUnexpectedPopulatedInertPredecessor()
    {
        var ct = TestContext.Current.CancellationToken;
        // Never clear or reuse a predecessor containing synthetic history.
        // Each control owns a fresh independently disposable database.
        foreach (var contents in new[] { "invitation", "receipt", "revocation" })
        {
            await using var database = CreateContainer();
            await StartAsync(database, ct);
            var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
            {
                Host = Loopback,
                Pooling = false
            };
            await FeedbackDerivedReleaseGateChecks.VerifyAsync(connection.ConnectionString, ct, populatedPredecessor: contents);
        }
    }

    [Fact]
    public async Task FeedbackInvitationRevisionsAreInertImmutableAndReciprocal()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await FeedbackInvitationRevisionChecks.VerifyAsync(connection.ConnectionString, ct, populatedPredecessor: null);
    }

    [Theory]
    [InlineData("gate")]
    [InlineData("invitation")]
    [InlineData("receipt")]
    [InlineData("revocation")]
    public async Task FeedbackInvitationRevisionsRejectUnexpectedPopulatedInertPredecessor(string contents)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await FeedbackInvitationRevisionChecks.VerifyAsync(connection.ConnectionString, ct, populatedPredecessor: contents);
    }

    [Fact]
    public Task FeedbackOperationsAreExactSingleUseAndProcessBound() =>
        WithFeedbackDatabase(FeedbackAccessChecks.Operations);

    [Fact]
    public Task FeedbackProcessExpiryAndClockReversalArePermanent() =>
        WithFeedbackDatabase(FeedbackAccessChecks.Expiration);

    [Fact]
    public Task FeedbackStaffRequiresCurrentExplicitAuthorityAndExactRelease() =>
        WithFeedbackDatabase(FeedbackAccessChecks.Authorization);

    [Fact]
    public Task FeedbackAccessPreservesAccountHistoryAndExactPrivileges() =>
        WithFeedbackDatabase((connection, ct) => FeedbackAccessChecks.Upgrade(connection, ct, null));

    [Theory]
    [InlineData("gate")]
    [InlineData("invitation")]
    [InlineData("terminal")]
    [InlineData("receipt")]
    [InlineData("revocation")]
    public Task FeedbackAccessRejectsUnexpectedPrivateHistory(string contents) =>
        WithFeedbackDatabase((connection, ct) => FeedbackAccessChecks.Upgrade(connection, ct, contents));

    [Fact]
    public Task FeedbackActiveProfileRejectsCatalogAndHistoryDrift() =>
        WithFeedbackDatabase(FeedbackAccessChecks.RecoveryProfile);

    [Fact]
    public Task FeedbackAccessPoliciesEnforceExactScopeAndLocks() =>
        WithFeedbackDatabase(FeedbackAccessChecks.Policies);

    [Fact]
    public Task FeedbackStarsAndReceiptsRequireExactDeferredReciprocity() =>
        WithFeedbackDatabase(FeedbackAccessChecks.Reciprocity);

    [Fact]
    public Task FeedbackWritersSerializeAcrossIndependentConnections() =>
        WithFeedbackDatabase(FeedbackAccessChecks.Concurrency);

    [Fact]
    public Task FeedbackRollbackUnknownCommitAndPooledReuseFailClosed() =>
        WithFeedbackDatabase(FeedbackAccessChecks.RollbackAndPooling);

    [Fact]
    public Task FeedbackWritersFirstTakeOnlyTransactionLocksAndRespectCancellation() =>
        WithFeedbackDatabase(FeedbackAccessChecks.LockCommands);

    private static async Task WithFeedbackDatabase(Func<string, CancellationToken, Task> check)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = CreateContainer();
        await StartAsync(database, ct);
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(database.GetConnectionString())
        {
            Host = Loopback,
            Pooling = false
        };
        await check(connection.ConnectionString, ct);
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

    private static PostgreSqlContainer CreateContainer()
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

    private static async Task StartAsync(IContainer database, CancellationToken cancellation)
    {
        await database.StartAsync(cancellation);
        using var api = new DockerClientBuilder()
            .WithEndpoint(PodmanEndpoint().Endpoint)
            .Build();
        var inspection = await api.Containers.InspectContainerAsync(database.Id, cancellation);
        Assert.NotNull(inspection.NetworkSettings?.Ports);
        var port = Assert.Single(inspection.NetworkSettings.Ports);
        Assert.Equal(PortKey, port.Key);
        Assert.NotNull(port.Value);
        var binding = Assert.Single(port.Value);
        Assert.Equal(Loopback, binding.HostIP);
        Assert.True(ushort.TryParse(binding.HostPort, out var hostPort) && hostPort > 0);
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, hostPort, cancellation);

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
