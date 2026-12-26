using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal;
using CraftOS.CustomerPortal.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Xunit;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.PostgreSql.Tests;

// Independent, disposable PostgreSQL 18.7 databases. Only the operator builds
// fixtures and inspects stored facts. CaseService runs on separate connections
// as the existing runtime role, with synthetic upstream authorization.
internal static partial class FeedbackAccessChecks
{
    private const string Prior = "20261226002000_FeedbackInvitationRevisions";
    private const string Current = "20261226013500_FeedbackAccess";
    private static readonly Guid Tenant = Id(1), Company = Id(5), Customer = Id(4), Recipient = Id(7),
        Actor = Id(8), Member = Id(9), Employee = Id(10);
    private static Guid Id(int kind, int n = 1) => Guid.Parse($"{kind:x}0000000-0000-0000-0000-{n:D12}");
    private static Release Scope(int n) => new(Tenant, Id(2, n), Company, Customer, Id(6, n));
    private static byte[] Digest(int n) => System.Security.Cryptography.SHA256.HashData(Id(13, n).ToByteArray());

    private static async Task Exec(NpgsqlConnection connection, string sql, CancellationToken ct,
        NpgsqlTransaction? tx = null)
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<object?> Scalar(NpgsqlConnection connection, string sql, CancellationToken ct,
        NpgsqlTransaction? tx = null)
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        return await command.ExecuteScalarAsync(ct);
    }

    private static async Task Atomic(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var tx = await connection.BeginTransactionAsync(ct);
        await Exec(connection, sql, ct, tx);
        await tx.CommitAsync(ct);
    }

    private static async Task Reject(string state, Func<Task> action, string? constraint = null)
    {
        var error = Assert.IsType<PostgresException>((await Record.ExceptionAsync(action))?.GetBaseException());
        Assert.Equal(state, error.SqlState);
        if (constraint is not null) Assert.Equal(constraint, error.ConstraintName);
    }

    private static async Task Refuse(CustomerError expected, Func<Task> action) =>
        Assert.Equal(expected, (await Assert.ThrowsAsync<CustomerException>(action)).Error);

    private static async Task<CustomerPortalDbContext> Migrate(NpgsqlConnection op, string? target, CancellationToken ct)
    {
        await op.OpenAsync(ct);
        Assert.Equal("180007", await Scalar(op, "SHOW server_version_num", ct));
        await Exec(op, """
            -- Match the bootstrap attributes without provisioning credentials.
            CREATE ROLE craftos_host_runtime LOGIN NOINHERIT PASSWORD NULL;
            CREATE ROLE craftos_portal_owner NOLOGIN NOINHERIT;
            CREATE ROLE craftos_host_migrator LOGIN NOINHERIT PASSWORD NULL;
            GRANT craftos_portal_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
            CREATE SCHEMA portal AUTHORIZATION craftos_portal_owner;
            GRANT USAGE ON SCHEMA portal TO craftos_host_runtime;
            ALTER DEFAULT PRIVILEGES FOR ROLE craftos_portal_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
            SET ROLE craftos_portal_owner;
            """, ct);
        var options = new DbContextOptionsBuilder<CustomerPortalDbContext>();
        CustomerPortalDbContext.Configure(options, op);
        var db = new CustomerPortalDbContext(options.Options);
        Assert.False(db.Database.HasPendingModelChanges());
        await db.Database.MigrateAsync(target, ct);
        await db.Database.MigrateAsync(target, ct);
        Assert.Equal(target ?? Current, (await db.Database.GetAppliedMigrationsAsync(ct)).Last());
        await Exec(op, "RESET ROLE", ct);
        return db;
    }

    private static async Task<CustomerPortalDbContext> Runtime(string connection, CancellationToken ct,
        params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<CustomerPortalDbContext>();
        CustomerPortalDbContext.Configure(options, connection);
        var db = new CustomerPortalDbContext(options.AddInterceptors(interceptors).Options);
        await db.Database.OpenConnectionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        Assert.Equal("craftos_host_runtime", await Scalar(Session(db), "SELECT current_user::text", ct));
        return db;
    }

    private static NpgsqlConnection Session(CustomerPortalDbContext db) =>
        (NpgsqlConnection)db.Database.GetDbConnection();

    private static Task Seed(NpgsqlConnection op, int n, CancellationToken ct) => Exec(op, $"""
        INSERT INTO portal.case_grant
            (tenant_id, id, company_id, customer_id, order_id, user_id, label, actor_id, occurred_at)
        VALUES ('{Tenant}','{Id(2, n)}','{Company}','{Customer}','{Id(6, n)}',
                '{Recipient}','synthetic','{Actor}',clock_timestamp()-interval '2 days')
        """, ct);

    private static async Task<Guid> Head(NpgsqlConnection op, int n, CancellationToken ct) =>
        Assert.IsType<Guid>(await Scalar(op, $"""
            SELECT invitation_id FROM portal.feedback_invitation WHERE tenant_id='{Tenant}'
              AND grant_id='{Id(2, n)}' ORDER BY revision DESC LIMIT 1
            """, ct));

    private static async Task Clean(NpgsqlConnection connection, CancellationToken ct) =>
        Assert.Equal(true, await Scalar(connection, """
            SELECT NOT EXISTS (SELECT FROM pg_catalog.pg_locks
                               WHERE pid=pg_backend_pid() AND locktype='advisory')
               AND NOT EXISTS (SELECT FROM unnest(ARRAY['tenant_id','actor_id','companies','portal',
                               'feedback_membership_id','feedback_employee_id','feedback_grant_id',
                               'feedback_company_id','feedback_customer_id','feedback_order_id',
                               'feedback_invitation_id']) k WHERE nullif(current_setting('craftos.'||k,true),'') IS NOT NULL)
            """, ct));

    private static readonly string[] Rights = ["portal.feedback.invite", "crm.customers.read",
        "projects.orders.read", "crm.feedback.read", "portal.cases.share"];

    private static FeedbackStaffAccess.Checks ChecksFor(IEnumerable<string> rights) =>
        new(rights.Contains(Rights[0]), rights.Contains(Rights[1]), rights.Contains(Rights[2]),
            rights.Contains(Rights[3]), rights.Contains(Rights[4]));

    private sealed class Access : FeedbackStaffAccess, IPortalPrincipal, IOrderRegister, ICustomerLink
    {
        internal FeedbackStaff Staff = new(Tenant, Company, Actor, Member, Employee, Member, true, false, ChecksFor(Rights));
        internal CustomerScope CustomerAccess = new(Tenant, Actor, Member,
            new(false, false, false, false, false, new(false, false, false, false),
                JsonSerializer.Deserialize<ActivityRights>("{}")! with
                { ReadOrders = true, ReadFeedback = true, ShareCase = true }), [new(Company, "synthetic")], false);
        internal bool Enabled = true, Archived;
        internal Guid? WrongOrder;
        internal int OrderReads;
        internal bool Held;
        internal Task BeforeOrder = Task.CompletedTask;
        internal Task AfterEmployeeAction = Task.CompletedTask;
        internal Func<Task>? AfterPortalCommit;
        public Guid SessionUser { get; set; } = Actor;
        public Task<bool> IsEnabled(Guid userId, CancellationToken ct) =>
            Task.FromResult(Enabled && (userId == Actor || userId == Recipient));

        internal CaseService Service(CustomerPortalDbContext db, FeedbackLinkProcess process) =>
            new(db, this, this, this, null!, null!) { FeedbackProcess = process, FeedbackAccess = this };

        protected internal override async Task WithCurrentEmployee(Release release,
            Func<FeedbackStaff, Func<CancellationToken, Task>, Task> action, CancellationToken ct)
        {
            Assert.False(Held);
            Held = true;
            try
            {
                await action(Staff, _ => Task.CompletedTask);
                await AfterEmployeeAction.WaitAsync(TimeSpan.FromSeconds(10), ct);
                if (AfterPortalCommit is { } afterCommit) await afterCommit();
            }
            finally { Held = false; }
        }

        public Task<T> WithCustomer<T>(Guid tenantId, Guid customerId, bool requireActive,
            Func<CustomerScope, Task<T>> action, CancellationToken ct)
        {
            if (tenantId != Tenant || customerId != Customer || (requireActive && Archived))
                throw new CustomerException(CustomerError.NotFound);
            return action(CustomerAccess);
        }

        public async Task<OrderEntry> Read(Guid tenantId, Guid customerId, Guid id, CancellationToken ct)
        {
            await BeforeOrder.WaitAsync(TimeSpan.FromSeconds(10), ct);
            OrderReads++;
            return new OrderEntry(WrongOrder ?? id, customerId, Company, "S", "synthetic", DateTime.UtcNow);
        }

        public Task<T> WithDirectory<T>(Guid tenantId, Func<CustomerScope, Func<Guid[], Task<CustomerSummary[]>>,
            Task<T>> action, CancellationToken ct) => throw new InvalidOperationException();
        public Task<OrderEntry> Register(Guid tenantId, Guid customerId, RegisterOrder input, CancellationToken ct) =>
            throw new InvalidOperationException();
        public Task<OrderHistory> History(Guid tenantId, Guid customerId, DateTime? before, Guid? beforeId, CancellationToken ct) =>
            throw new InvalidOperationException();
    }
}
