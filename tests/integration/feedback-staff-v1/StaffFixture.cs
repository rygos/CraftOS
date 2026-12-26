using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using CraftOS.Context;
using CraftOS.CRM;
using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal;
using CraftOS.Host;
using CraftOS.Host.Persistence;
using CraftOS.HumanResources;
using CraftOS.Identity;
using CraftOS.Identity.Contracts.V1;
using CraftOS.PostgreSql.Tests;
using CraftOS.Projects;
using CraftOS.Tenancy;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

// Test-only entry point. No web server or service registration. The operator
// seeds and observes the private cluster only. All product code uses the real
// craftos_host_runtime credentials and the ordinary request authentication.
internal static class StaffFixture
{
    private static readonly Guid Tenant = Guid.NewGuid(), Company = Guid.NewGuid(), Customer = Guid.NewGuid(),
        Owner = Guid.NewGuid(), User = Guid.NewGuid(), Member = Guid.NewGuid(), Employee = Guid.NewGuid(),
        Role = Guid.NewGuid(), Recipient = Guid.NewGuid(), OwnerEmployee = Guid.NewGuid();
    private static readonly string[] Rights = [PermissionNames.InviteFeedback, PermissionNames.ReadCustomers,
        PermissionNames.ReadOrders, PermissionNames.ReadFeedback, PermissionNames.ShareCase];
    private static readonly CancellationTokenSource Limit = new(TimeSpan.FromSeconds(75));
    private static CancellationToken Ct => Limit.Token;
    private static NpgsqlConnection op = null!;
    private static string runtime = null!;
    private static string phase = "startup";

    private static void Check(bool ok)
    {
        if (!ok) throw new InvalidOperationException();
    }

    private static async Task<object?> Sql(string statement, params object[] values)
    {
        await using var cmd = new NpgsqlCommand(statement, op) { CommandTimeout = 5 };
        foreach (var value in values) cmd.Parameters.Add(new NpgsqlParameter { Value = value });
        return await cmd.ExecuteScalarAsync(Ct);
    }

    private static async Task Seed()
    {
        Check(Equals("180007", await Sql("SHOW server_version_num")));
        Check(Equals(true, await Sql("""
            SELECT NOT EXISTS (SELECT FROM tenancy.tenant) AND NOT EXISTS (SELECT FROM identity.account)
               AND NOT EXISTS (SELECT FROM portal.case_grant) AND NOT EXISTS (SELECT FROM personnel.employee)
            """)));
        await Sql($"""
            INSERT INTO identity.account(id,handle,display_name,theme,density,enabled,revision)
              VALUES ('{User}','synthetic-a','A','light','standard',true,1),
                     ('{Owner}','synthetic-b','B','light','standard',true,1);
            INSERT INTO tenancy.tenant(id,name,revision,creator_id,request_id)
              VALUES ('{Tenant}','Synthetic',1,'{Owner}',uuidv7());
            INSERT INTO tenancy.membership(tenant_id,user_id,id)
              VALUES ('{Tenant}','{User}','{Member}'),('{Tenant}','{Owner}',uuidv7());
            INSERT INTO tenancy.company(tenant_id,id,name) VALUES ('{Tenant}','{Company}','Synthetic');
            INSERT INTO tenancy.company_access(tenant_id,company_id,user_id)
              VALUES ('{Tenant}','{Company}','{User}'),('{Tenant}','{Company}','{Owner}');
            INSERT INTO identity.permission_role(tenant_id,id,name,name_key,permissions)
              VALUES ('{Tenant}','{Role}','Synthetic','SYNTHETIC',ARRAY[]::text[]);
            INSERT INTO identity.member_policy(tenant_id,membership_id,user_id,role_ids,allowed,denied)
              SELECT tenant_id,id,user_id,ARRAY['{Role}'::uuid],ARRAY[]::text[],ARRAY[]::text[]
                FROM tenancy.membership WHERE tenant_id='{Tenant}';
            INSERT INTO personnel.employee(tenant_id,id,company_id,number,actor_id,occurred_at)
              VALUES ('{Tenant}','{Employee}','{Company}','S1','{Owner}',now()),
                     ('{Tenant}','{OwnerEmployee}','{Company}','S0','{Owner}',now());
            INSERT INTO personnel.employee_revision(tenant_id,employee_id,company_id,revision,name,job,
                                                    membership_id,active,actor_id,occurred_at)
              VALUES ('{Tenant}','{Employee}','{Company}',1,'Synthetic','Test','{Member}',true,'{Owner}',now());
            INSERT INTO personnel.employee_revision(tenant_id,employee_id,company_id,revision,name,job,
                                                    membership_id,active,actor_id,occurred_at)
              SELECT tenant_id,'{OwnerEmployee}','{Company}',1,'Synthetic','Test',id,true,'{Owner}',now()
                FROM tenancy.membership WHERE tenant_id='{Tenant}' AND user_id='{Owner}';
            INSERT INTO crm.customer(tenant_id,id,number,kind,name,revision,archived,creator_id,request_id,request_digest)
              VALUES ('{Tenant}','{Customer}','S','business','Synthetic',1,false,'{Owner}',uuidv7(),repeat('0',64));
            INSERT INTO crm.customer_number_claim(tenant_id,number,customer_id,origin,actor_id,occurred_at,kind)
              VALUES ('{Tenant}','S','{Customer}','manual','{Owner}',now(),'customer');
            """);
        await Sql("UPDATE identity.permission_role SET permissions=$1 WHERE id=$2", Rights, Role);
    }

    private static async Task<Release> Grant()
    {
        var scope = new Release(Tenant, Guid.NewGuid(), Company, Customer, Guid.NewGuid());
        await Sql($"""
            INSERT INTO projects.customer_order(tenant_id,id,customer_id,company_id,number,title,actor_id,occurred_at)
              VALUES ('{Tenant}','{scope.OrderId}','{Customer}','{Company}','{scope.OrderId.ToString("N").ToUpperInvariant()}','Synthetic','{User}',now());
            INSERT INTO portal.case_grant(tenant_id,id,company_id,customer_id,order_id,user_id,label,actor_id,occurred_at)
              VALUES ('{Tenant}','{scope.GrantId}','{Company}','{Customer}','{scope.OrderId}','{Recipient}',
                      'Synthetic','{User}',now()-interval '1 day');
            """);
        return scope;
    }

    private static async Task<bool> Stored(Release scope) => Equals(true, await Sql("""
        SELECT EXISTS(SELECT FROM portal.feedback_invitation WHERE tenant_id=$1 AND grant_id=$2
          AND company_id=$3 AND customer_id=$4 AND order_id=$5 AND issued_by=$6 AND issuer_membership_id=$7)
        """, Tenant, scope.GrantId, Company, Customer, scope.OrderId, User, Member));

    private static DbContextOptions<IdentityDbContext> Identity()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>();
        IdentityDbContext.Configure(options, runtime);
        return options.Options;
    }

    private static async Task<RequestActor> Login(IdentityDbContext db, Guid user, bool token)
    {
        var reader = new PermissionReader(db);
        var actor = new RequestActor(new AccountRegistry(db), new SignInService(db, null!, null!), reader);
        if (user == Guid.Empty) return actor;
        var bearer = (token ? "at_" : "ss_") + RandomNumberGenerator.GetHexString(64, lowercase: true);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(bearer)));
        await Sql("""
            INSERT INTO identity.access_grant(id,user_id,label,digest,issued_at,expires_at,absolute_end,tenant_id,membership_id)
              VALUES (uuidv7(),$1,'Synthetic',$2,now()-interval '1 minute',now()+interval '10 minutes',
                      now()+interval '1 hour',CASE WHEN $3 THEN $4 END, CASE WHEN $3 THEN $5 END)
            """, user, hash, token, Tenant, Member);
        var context = new DefaultHttpContext { RequestAborted = Ct };
        context.Request.Headers.Authorization = "Bearer " + bearer;
        Check(await actor.Authenticate(context, null));
        Check(actor.UserId == user && actor.Kind == (token ? AccessKind.ApiToken : AccessKind.Session));
        return actor;
    }

    private sealed class Interrupted : Exception;
    private sealed class Inserted(Func<Task> check) : DbCommandInterceptor
    {
        public override async ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData data,
            int result, CancellationToken ct = default)
        {
            if (command.CommandText.Contains("INSERT INTO portal.feedback_invitation", StringComparison.Ordinal))
                await check();
            return result;
        }
    }

    private sealed class Commit(bool after) : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData data, InterceptionResult result, CancellationToken ct = default) =>
            after ? ValueTask.FromResult(result) : throw new Interrupted();

        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData data,
            CancellationToken ct = default) => throw new Interrupted();
    }

    private static async Task Request(Release scope, StaffProbe probe, bool revoke = false, Guid? user = null,
        bool token = false, Func<RequestActor, Task>? before = null, IInterceptor? intercept = null,
        CancellationToken? cancellation = null)
    {
        await using var connection = new NpgsqlConnection(runtime);
        var tenantOptions = new DbContextOptionsBuilder<TenancyDbContext>();
        TenancyDbContext.Configure(tenantOptions, connection);
        await using var tenancy = new TenancyDbContext(tenantOptions.Options);
        await using var db = new IdentityDbContext(Identity());
        var actor = await Login(db, user ?? User, token);
        var membership = new TenantService(tenancy, actor, null!, null!, null!, null!);
        var gate = new TenantGate(membership, actor, new PermissionReader(db));
        var hrOptions = new DbContextOptionsBuilder<HumanResourcesDbContext>();
        HumanResourcesDbContext.Configure(hrOptions, runtime);
        await using var hr = new HumanResourcesDbContext(hrOptions.Options);
        var employees = new EmployeeDirectory(hr, gate, new WorkplaceDirectory(membership, new AccountRegistry(db), actor));
        var crmOptions = new DbContextOptionsBuilder<CrmDbContext>();
        CrmDbContext.Configure(crmOptions, runtime);
        await using var crm = new CrmDbContext(crmOptions.Options);
        var access = new CustomerAccess(gate);
        var customers = new CustomerService(crm, access, null!);
        var projectOptions = new DbContextOptionsBuilder<ProjectsDbContext>();
        ProjectsDbContext.Configure(projectOptions, runtime);
        await using var projects = new ProjectsDbContext(projectOptions.Options);
        var orders = new OrderRegister(projects, customers, null!, access, customers, null!, null!, null!, null!,
            TimeProvider.System, null!, null!);
        var portalOptions = new DbContextOptionsBuilder<CustomerPortalDbContext>();
        CustomerPortalDbContext.Configure(portalOptions, runtime);
        if (intercept != null) portalOptions.AddInterceptors(intercept);
        await using var portal = new CustomerPortalDbContext(portalOptions.Options);
        var staff = new FeedbackStaffAdapter(actor, gate, employees, Identity());
        if (before != null) await before(actor);
        await probe.Apply(portal, new PortalPrincipal(actor), customers, orders, staff, scope, revoke, cancellation ?? Ct);
    }

    private static async Task Denied(Release scope, Guid? user = null, bool token = false,
        Func<RequestActor, Task>? before = null, IInterceptor? intercept = null)
    {
        var test = new StaffProbe();
        var stored = await Sql("SELECT count(*) FROM portal.feedback_invitation");
        try { await Request(scope, test, user: user, token: token, before: before, intercept: intercept); }
        catch (Exception error) when (error is AccountException { Error: AccountError.Unauthorized or AccountError.Forbidden }
            or ModuleException { Failure: Failure.Forbidden }
            or TenantException { Reason: Reason.NotFound or Reason.Forbidden }
            or CustomerException { Error: CustomerError.NotFound or CustomerError.Forbidden or CustomerError.Conflict })
        {
            Check(!test.Confirmed && Equals(stored, await Sql("SELECT count(*) FROM portal.feedback_invitation")));
            return;
        }
        throw new InvalidOperationException();
    }

    private static async Task WaitForBlock(Task running)
    {
        for (var i = 0; i < 250 && !running.IsCompleted; i++)
        {
            if (Equals(true, await Sql("""
                SELECT EXISTS(SELECT FROM pg_stat_activity WHERE usename='craftos_host_runtime'
                    AND pg_backend_pid()=ANY(pg_blocking_pids(pid)))
                """))) return;
            await Task.Delay(20, Ct);
        }
        if (running.IsCompleted) await running;
        throw new InvalidOperationException();
    }

    private static async Task LoseWhileWaiting(Release scope, string takeLock, Func<RequestActor, Task> change)
    {
        // Authenticate on a committed synthetic session before the independent
        // control transaction takes the contested lock.
        var ready = new TaskCompletionSource<RequestActor>(TaskCreationOptions.RunContinuationsAsynchronously);
        var proceed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = Denied(scope, before: actor => { ready.SetResult(actor); return proceed.Task.WaitAsync(Ct); });
        if (await Task.WhenAny(ready.Task, running) == running)
        {
            await running;
            throw new InvalidOperationException();
        }
        var principal = await ready.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        await using var tx = await op.BeginTransactionAsync(Ct);
        await Sql(takeLock);
        proceed.SetResult();
        await WaitForBlock(running);
        await change(principal);
        await tx.CommitAsync(Ct);
        await running.WaitAsync(TimeSpan.FromSeconds(8), Ct);
    }

    private static async Task Held(Release scope)
    {
        // Run immediately after the insert on a different connection. The release,
        // tenant, personnel, user status, account and customer must all be held.
        var (first, second) = StaffProbe.LockKey(scope);
        Check(Equals(true, await Sql($"""
            SELECT NOT pg_try_advisory_xact_lock({first},{second})
              AND NOT pg_try_advisory_xact_lock(hashtext('craftos.personnel'),hashtext('{Tenant:N}/{Company:N}'))
              AND NOT pg_try_advisory_xact_lock(hashtext('craftos.account_status'),hashtext('{User:N}'))
            """)));
        foreach (var target in new[] { $"tenancy.tenant WHERE id='{Tenant}'", $"identity.account WHERE id='{User}'",
            $"crm.customer WHERE tenant_id='{Tenant}' AND id='{Customer}'" })
        {
            try { await Sql($"SELECT 1 FROM {target} FOR UPDATE NOWAIT"); }
            catch (PostgresException e) when (e.SqlState == "55P03") { continue; }
            throw new InvalidOperationException();
        }
    }

    private static Task<object?> EmployeeRevision(int revision, bool active, Guid member) => Sql($"""
        INSERT INTO personnel.employee_revision(tenant_id,employee_id,company_id,revision,name,job,
                                               membership_id,active,actor_id,occurred_at)
          VALUES ('{Tenant}','{Employee}','{Company}',{revision},'Synthetic','Test','{member}',{active},'{Owner}',now())
        """);

    private static async Task CancelContendedRequest(Release scope)
    {
        // A real customer writer holds the last contested row. The portal
        // operation is waiting there while the independent Identity context
        // blocks a real renewal. Cancel the wait and require both to unwind.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var ready = new TaskCompletionSource<RequestActor>(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var probe = new StaffProbe();
        var issue = Request(scope, probe, before: actor => { ready.SetResult(actor); return resume.Task.WaitAsync(Ct); },
            cancellation: stop.Token);
        var actor = await ready.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        await using var writer = await op.BeginTransactionAsync(Ct);
        await Sql("SELECT id FROM crm.customer WHERE id=$1 FOR UPDATE", Customer);
        resume.SetResult();
        await WaitForBlock(issue);

        await using var identity = new IdentityDbContext(Identity());
        var renewal = new SessionService(identity, actor).Renew(Ct);
        for (var i = 0; i < 200 && !renewal.IsCompleted; i++)
        {
            if (Equals(true, await Sql("""
                SELECT count(DISTINCT pid) >= 2 FROM pg_locks WHERE NOT granted AND locktype='transactionid'
                """))) break;
            await Task.Delay(20, Ct);
        }
        Check(!renewal.IsCompleted && Equals(true, await Sql("""
            SELECT count(DISTINCT pid) >= 2 FROM pg_locks WHERE NOT granted AND locktype='transactionid'
            """)));
        stop.Cancel();
        try { await issue.WaitAsync(TimeSpan.FromSeconds(5), Ct); throw new InvalidOperationException(); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested && !Ct.IsCancellationRequested) { }
        Check((await renewal.WaitAsync(TimeSpan.FromSeconds(5), Ct)).SessionId == actor.AccessId);
        await writer.RollbackAsync(Ct);
        Check(!probe.Confirmed && !await Stored(scope));
    }

    private static async Task Verify()
    {
        phase = "positive";
        var good = await Grant();
        var test = new StaffProbe();
        var observed = false;
        await Request(good, test, intercept: new Inserted(async () =>
        {
            Check(!test.Confirmed);
            await Held(good);
            observed = true;
        }));
        Check(observed && test.Confirmed && await Stored(good));
        Console.WriteLine("PASS authenticated exact operation without scheduling and complete lock chain");

        phase = "rights";
        var scope = await Grant();
        await Denied(scope, Guid.Empty);
        await Denied(scope, Owner);
        await Denied(scope, token: true);
        foreach (var right in Rights)
        {
            await Sql("UPDATE identity.member_policy SET denied=ARRAY[$1] WHERE membership_id=$2", right, Member);
            await Denied(scope);
            try { await Request(good, test, revoke: true); throw new InvalidOperationException(); }
            catch (ModuleException e) when (e.Failure == Failure.Forbidden) { Check(test.Confirmed); }
        }
        await Sql("UPDATE identity.member_policy SET denied=ARRAY[]::text[] WHERE membership_id=$1", Member);
        Check(Equals(0L, await Sql("SELECT count(*) FROM portal.feedback_revocation")));
        await Request(good, test, revoke: true);
        Check(!test.Confirmed && Equals(1L, await Sql("SELECT count(*) FROM portal.feedback_revocation")));
        Console.WriteLine("PASS creator and token exclusion and five personal denies for issue and revoke");

        phase = "scope";
        foreach (var foreign in new[] { scope with { TenantId = Guid.NewGuid() }, scope with { CompanyId = Guid.NewGuid() },
            scope with { CustomerId = Guid.NewGuid() }, scope with { GrantId = good.GrantId },
            scope with { OrderId = good.OrderId } })
            await Denied(foreign);
        await Sql("UPDATE crm.customer SET archived=true WHERE id=$1", Customer);
        await Denied(scope);
        await Sql("UPDATE crm.customer SET archived=false WHERE id=$1", Customer);
        await Sql("DELETE FROM tenancy.company_access WHERE user_id=$1 AND company_id=$2", User, Company);
        await Denied(scope);
        await Sql("INSERT INTO tenancy.company_access(tenant_id,company_id,user_id) VALUES ($1,$2,$3)", Tenant, Company, User);
        var withdrawn = await Grant();
        await Sql("UPDATE portal.case_grant SET revoked_at=now(),revoked_by=$1 WHERE id=$2", Owner, withdrawn.GrantId);
        await Denied(withdrawn);
        Console.WriteLine("PASS foreign scope customer archive company withdrawal and release revocation");

        phase = "membership";
        var tenantLock = $"SELECT id FROM tenancy.tenant WHERE id='{Tenant}' FOR UPDATE";
        await LoseWhileWaiting(scope, tenantLock, _ =>
            Sql("UPDATE identity.permission_role SET permissions=ARRAY[]::text[] WHERE id=$1", Role));
        await Sql("UPDATE identity.permission_role SET permissions=$1 WHERE id=$2", Rights, Role);
        await LoseWhileWaiting(scope, tenantLock, _ =>
            Sql("UPDATE tenancy.membership SET id=uuidv7() WHERE tenant_id=$1 AND user_id=$2", Tenant, User));
        await Sql("UPDATE tenancy.membership SET id=$1 WHERE tenant_id=$2 AND user_id=$3", Member, Tenant, User);
        var staffLock = $"SELECT pg_advisory_xact_lock(hashtext('craftos.personnel'),hashtext('{Tenant:N}/{Company:N}'))";
        await LoseWhileWaiting(scope, staffLock, _ => EmployeeRevision(2, false, Member));
        await EmployeeRevision(3, true, Guid.NewGuid());
        await Denied(scope);
        await EmployeeRevision(4, true, Member);
        var other = Guid.NewGuid();
        await Sql($"""
            INSERT INTO personnel.employee(tenant_id,id,company_id,number,actor_id,occurred_at)
              VALUES ('{Tenant}','{other}','{Company}','S2','{Owner}',now());
            INSERT INTO personnel.employee_revision(tenant_id,employee_id,company_id,revision,name,job,
                                                    membership_id,active,actor_id,occurred_at)
              VALUES ('{Tenant}','{other}','{Company}',1,'Synthetic','Test','{Member}',true,'{Owner}',now());
            """);
        await Denied(scope);
        await Sql($"""
            INSERT INTO personnel.employee_revision(tenant_id,employee_id,company_id,revision,name,job,
                                                    membership_id,active,actor_id,occurred_at)
              VALUES ('{Tenant}','{other}','{Company}',2,'Synthetic','Test',NULL,false,'{Owner}',now());
            """);
        Console.WriteLine("PASS real waiters role removal membership change and latest unique active employee");

        phase = "session";
        var (hi, lo) = StaffProbe.LockKey(scope);
        var releaseLock = $"SELECT pg_advisory_xact_lock({hi},{lo})";
        foreach (var renew in new[] { true, false })
        {
            await LoseWhileWaiting(scope, releaseLock, async actor =>
            {
                await using var db = new IdentityDbContext(Identity());
                var sessions = new SessionService(db, actor);
                if (renew) Check((await sessions.Renew(Ct)).SessionId == actor.AccessId);
                else await sessions.Revoke(actor.AccessId, Ct);
            });
        }
        await Denied(scope, before: async actor =>
        {
            // Even a valid new generation with the same session ID must not
            // be substituted into a previously constructed staff operation.
            await using var db = new IdentityDbContext(Identity());
            var renewed = await new SessionService(db, actor).Renew(Ct);
            var context = new DefaultHttpContext { RequestAborted = Ct };
            context.Request.Headers.Authorization = "Bearer " + renewed.Access;
            Check(await actor.Authenticate(context, null) && actor.AccessId == renewed.SessionId);
        });
        var statusLock = $"SELECT pg_advisory_xact_lock(hashtext('craftos.account_status'),hashtext('{User:N}'))";
        await LoseWhileWaiting(scope, statusLock, _ => Sql("UPDATE identity.account SET enabled=false WHERE id=$1", User));
        await Sql("UPDATE identity.account SET enabled=true WHERE id=$1", User);
        Console.WriteLine("PASS same session renewal revocation and suspension during independent lock waits");

        phase = "final check";
        Guid session = Guid.Empty;
        var beforeCommit = false;
        await Denied(scope, before: actor =>
        {
            session = actor.AccessId;
            return Sql("UPDATE identity.access_grant SET expires_at=clock_timestamp()+interval '2 seconds' WHERE id=$1", session);
        }, intercept: new Inserted(async () =>
        {
            await Held(scope);
            while (!Equals(true, await Sql("SELECT expires_at <= clock_timestamp() FROM identity.access_grant WHERE id=$1", session)))
                await Task.Delay(30, Ct);
            beforeCommit = true;
        }));
        Check(beforeCommit);
        // Force an independent lost-generation observation after the insert.
        // Normal session writers serialize on the account as verified above.
        beforeCommit = false;
        await Denied(scope, before: actor => { session = actor.AccessId; return Task.CompletedTask; },
            intercept: new Inserted(async () =>
            {
                await Sql("UPDATE identity.access_grant SET revoked_at=clock_timestamp() WHERE id=$1", session);
                beforeCommit = true;
            }));
        Check(beforeCommit && Equals(1L, await Sql("SELECT count(*) FROM portal.feedback_invitation")));
        Console.WriteLine("PASS final session expiry and revocation roll back provisional writes");

        phase = "contention";
        await CancelContendedRequest(scope);
        Console.WriteLine("PASS blocked customer and concurrent renewal unwind on cancellation");

        phase = "interruption";
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var cancelled = new StaffProbe();
        try
        {
            await Request(scope, cancelled, intercept: new Inserted(() => { cancel.Cancel(); return Task.CompletedTask; }),
                cancellation: cancel.Token);
            throw new InvalidOperationException();
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested && !Ct.IsCancellationRequested)
        {
            Check(!cancelled.Confirmed && !await Stored(scope));
        }
        foreach (var after in new[] { false, true })
        {
            var fault = new StaffProbe();
            try { await Request(scope, fault, intercept: new Commit(after)); throw new InvalidOperationException(); }
            catch (Interrupted) { Check(!fault.Confirmed && await Stored(scope) == after); }
        }
        Check(Equals(2L, await Sql("SELECT count(*) FROM portal.feedback_invitation")));
        Console.WriteLine("PASS cancellation rollback and lost commit confirmation never publish a binding");

        phase = "cleanup";
        await using var pooled = new NpgsqlConnection(runtime);
        await pooled.OpenAsync(Ct);
        await using var query = new NpgsqlCommand("""
            SELECT current_user='craftos_host_runtime' AND current_user=session_user
             AND NOT EXISTS(SELECT FROM pg_roles WHERE rolname=current_user AND (rolsuper OR rolbypassrls))
             AND NOT EXISTS(SELECT FROM unnest(ARRAY['tenant_id','actor_id','company_id','membership_id','portal',
                     'feedback_employee_id','feedback_membership_id','feedback_grant_id','feedback_invitation_id'])
                     key WHERE NULLIF(current_setting('craftos.'||key,true),'') IS NOT NULL)
            """, pooled);
        Check(Equals(true, await query.ExecuteScalarAsync(Ct)));
        Check(Equals(true, await Sql("""
            SELECT NOT EXISTS(SELECT FROM pg_locks l JOIN pg_stat_activity a USING (pid)
               WHERE a.usename='craftos_host_runtime' AND l.locktype='advisory')
             AND NOT EXISTS(SELECT FROM pg_stat_activity WHERE usename='craftos_host_runtime' AND xact_start IS NOT NULL)
            """)));
        Console.WriteLine("PASS clean release and pool");
    }

    public static async Task<int> Main()
    {
        try
        {
            var settings = DatabaseAccess.ReadFile(".craftos-dev/host-runtime.conn", DatabaseAccess.RuntimeRole);
            Check(settings.Host == "127.0.0.1" && settings.Database == "craftos" &&
                Path.GetFileName(Environment.CurrentDirectory).StartsWith("staff-431-", StringComparison.Ordinal));
            runtime = settings.ConnectionString;
            var admin = new NpgsqlConnectionStringBuilder(runtime)
            {
                Username = "postgres", Password = File.ReadAllText("init-pass").Trim(), Pooling = false
            };
            await using var control = new NpgsqlConnection(admin.ConnectionString);
            op = control;
            await control.OpenAsync(Ct);
            phase = "seed";
            await Seed();
            await Verify();
            return 0;
        }
        catch (Exception error)
        {
            var code = error.GetBaseException() is PostgresException pg ? pg.SqlState : "none";
            var line = new System.Diagnostics.StackTrace(error, true).GetFrames()
                .FirstOrDefault(f => f.GetMethod()?.DeclaringType?.DeclaringType == typeof(StaffFixture))?.GetFileLineNumber();
            Console.WriteLine($"FAIL {phase} {error.GetType().Name} {code} {line}");
            return 1;
        }
        finally { NpgsqlConnection.ClearAllPools(); }
    }
}
