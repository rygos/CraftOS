using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using CraftOS.Catalog;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Host.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Xunit;

namespace CraftOS.Host.Tests;

// QA-only on an exact isolated runner. Synthetic actors exercise existing
// Catalog authorization and PostgreSQL tenant RLS, not a deployed login.
public sealed class CatalogMaterialLookupPgDiagnostic
{
    private const string RuntimeFile = "CRAFTOS_QA_CATALOG_RUNTIME_FILE";
    private const string PrivateRoot = "CRAFTOS_QA_CATALOG_ROOT";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Connection()
    {
        if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            throw new InvalidOperationException("Isolated catalog diagnostic required.");
        var root = Environment.GetEnvironmentVariable(PrivateRoot);
        var file = Environment.GetEnvironmentVariable(RuntimeFile);
        if (root is null || file is null || !Path.IsPathFullyQualified(root) ||
            Path.GetFullPath(root) != root || Path.GetFileName(root).StartsWith("craftos-catalog-read.", StringComparison.Ordinal) == false ||
            file != Path.Combine(root, "actual", "state", "host-runtime.conn"))
            throw new InvalidOperationException("Private catalog diagnostic configuration required.");
        foreach (var directory in new[] { root, Path.Combine(root, "actual"), Path.Combine(root, "actual", "state") })
            if (!Directory.Exists(directory) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
                File.GetUnixFileMode(directory) != (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute))
                throw new InvalidOperationException("Private catalog diagnostic directory required.");
        if (!File.Exists(file) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0 ||
            File.GetUnixFileMode(file) != (UnixFileMode.UserRead | UnixFileMode.UserWrite))
            throw new InvalidOperationException("Private catalog diagnostic connection required.");
        var settings = DatabaseAccess.ReadFile(file, DatabaseAccess.RuntimeRole);
        if (settings.Host != "127.0.0.1" || settings.Database != "craftos" || settings.Port < 1024 ||
            !int.TryParse(Environment.GetEnvironmentVariable("CRAFTOS_QA_CATALOG_PORT"), out var port) || port != settings.Port)
            throw new InvalidOperationException("Disposable catalog loopback database required.");
        settings.Pooling = false;
        return settings.ConnectionString;
    }

    private static CatalogDbContext Context(string connection, IInterceptor? interceptor = null)
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>();
        CatalogDbContext.Configure(options, connection);
        if (interceptor is not null) options.AddInterceptors(interceptor);
        return new CatalogDbContext(options.Options);
    }

    private sealed class Gate(ModuleActor actor) : ITenantGate
    {
        public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return action(actor);
        }
    }

    private static ModuleActor Actor(Guid tenant, bool edit = false) => new(tenant, Guid.NewGuid(), Guid.NewGuid(),
        false, edit ? new HashSet<string> { "catalog.products.read", "catalog.products.edit", "catalog.substitutes.approve" }
                   : new HashSet<string> { "catalog.products.read" });

    private sealed record Fixture(ProductView Product, MarkView Label, MarkView PrivateLabel);

    private static async Task<Fixture> Seed(CatalogService catalog, Guid tenant, string privateCode)
    {
        var maker = await catalog.Register(tenant, true, new("QA-MAKER", "Synthetic maker"), Ct);
        var group = await catalog.Register(tenant, false, new("QA-GROUP", "Synthetic group"), Ct);
        var product = await catalog.Add(tenant, new("QA-PRODUCT", "Synthetic article", maker.Id,
            "QA-MAKER-NO", group.Id, [], []), Ct);
        var variant = Assert.Single(product.Variants);
        var label = await catalog.Mark(tenant, variant.Id, new("seal-Ab01", "https://example.invalid/fixture-only", "batch1", null), Ct);
        var privateLabel = await catalog.Mark(tenant, variant.Id, new(privateCode, "qr-" + privateCode, null, null), Ct);
        return new(product, label, privateLabel);
    }

    private static async Task VerifyRuntimeAndRls(string connection, ModuleActor a, ModuleActor b)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync(Ct);
        await using (var role = new NpgsqlCommand("""
            SELECT current_user = 'craftos_host_runtime' AND current_user = session_user
              AND EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname=current_user
                AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreaterole
                AND NOT rolcreatedb AND NOT rolreplication)
              AND NOT pg_catalog.pg_has_role(current_user,'craftos_catalog_owner','MEMBER')
              AND EXISTS (SELECT 1 FROM pg_catalog.pg_class WHERE oid='catalog.tracking_label'::regclass
                AND relrowsecurity AND relforcerowsecurity)
            """, db))
            Assert.True(await role.ExecuteScalarAsync(Ct) is true);

        foreach (var (actor, commit) in new[] { (a,true), (b,false) })
        {
            await using var tx = await db.BeginTransactionAsync(Ct);
            await using (var scope = new NpgsqlCommand("""
                SELECT set_config('craftos.tenant_id',@tenant,true),
                       set_config('craftos.actor_id',@user,true),
                       set_config('craftos.membership_id',@member,true),
                       set_config('craftos.operation','catalog.read',true)
                """, db, tx))
            {
                scope.Parameters.AddWithValue("tenant", actor.TenantId.ToString());
                scope.Parameters.AddWithValue("user", actor.UserId.ToString());
                scope.Parameters.AddWithValue("member", actor.MembershipId.ToString());
                await scope.ExecuteNonQueryAsync(Ct);
            }
            // Deliberately no tenant predicate: real PostgreSQL RLS is the
            // boundary here, not the application Where in the lookup.
            await using (var read = new NpgsqlCommand("SELECT tenant_id FROM catalog.tracking_label", db, tx))
            await using (var rows = await read.ExecuteReaderAsync(Ct))
            {
                var ids = new List<Guid>();
                while (await rows.ReadAsync(Ct)) ids.Add(rows.GetGuid(0));
                Assert.Equal(2, ids.Count);
                Assert.All(ids, id => Assert.Equal(actor.TenantId, id));
            }
            if (commit) await tx.CommitAsync(Ct); else await tx.RollbackAsync(Ct);
            await using var unscoped = new NpgsqlCommand("SELECT count(*) FROM catalog.tracking_label", db);
            Assert.Equal(0L, Assert.IsType<long>(await unscoped.ExecuteScalarAsync(Ct)));
        }
    }

    [Fact]
    public async Task ActualTenantRlsExactReadAndRetiredLabelDenial()
    {
        var connection = Connection();
        var a = Actor(Guid.NewGuid(), true);
        var b = Actor(Guid.NewGuid(), true);
        await using var ad = Context(connection);
        await using var bd = Context(connection);
        var ae = new CatalogService(ad, new Gate(a));
        var be = new CatalogService(bd, new Gate(b));
        var af = await Seed(ae, a.TenantId, "A-only");
        var bf = await Seed(be, b.TenantId, "B-only");
        await VerifyRuntimeAndRls(connection, a, b);
        var ar = new CatalogService(ad, new Gate(Actor(a.TenantId)));
        var br = new CatalogService(bd, new Gate(Actor(b.TenantId)));
        var scan = new Scan("barcode", af.Label.Barcode);
        var exactA = await ar.ReadExactMobileMaterialLabel(a.TenantId, scan, Ct);
        var exactB = await br.ReadExactMobileMaterialLabel(b.TenantId, scan, Ct);
        Assert.Equal(af.Product.Product.Id, exactA.ProductId);
        Assert.Equal(bf.Product.Product.Id, exactB.ProductId);
        Assert.Equal(af.Label, exactA.Label);
        Assert.Equal(bf.Label, exactB.Label);
        Assert.Equal(af.Product.Product.Revision, exactA.CatalogRevision);
        Assert.Equal(bf.Product.Product.Revision, exactB.CatalogRevision);
        Assert.NotEqual(exactA.VariantId, exactB.VariantId);
        Assert.Equal(exactA, await ar.ReadExactMobileMaterialLabel(a.TenantId, new("qr", af.Label.Qr), Ct));
        foreach (var denied in new[] { new Scan("barcode", bf.PrivateLabel.Barcode), new("barcode", "SEAL-AB01") })
            Assert.Equal(Failure.Unavailable, (await Assert.ThrowsAsync<ModuleException>(() =>
                ar.ReadExactMobileMaterialLabel(a.TenantId, denied, Ct))).Failure);
        Assert.Equal(Failure.Forbidden, (await Assert.ThrowsAsync<ModuleException>(() =>
            ar.ReadExactMobileMaterialLabel(b.TenantId, scan, Ct))).Failure);
        var noRead = new CatalogService(ad, new Gate(new ModuleActor(a.TenantId,
            Guid.NewGuid(), Guid.NewGuid(), false, new HashSet<string>())));
        Assert.Equal(Failure.Forbidden, (await Assert.ThrowsAsync<ModuleException>(() =>
            noRead.ReadExactMobileMaterialLabel(a.TenantId, scan, Ct))).Failure);

        var changed = await ae.AddVariant(a.TenantId, af.Product.Product.Id,
            new(af.Product.Product.Revision, "ALT", "Synthetic replacement"), Ct);
        var replacement = Assert.Single(changed.Variants, v => v.Id != af.Label.VariantId);
        changed = await ae.Approve(a.TenantId, changed.Product.Id, af.Label.VariantId,
            new(changed.Product.Revision, replacement.Id, "replacement"), Ct);
        var latest = await ar.ReadExactMobileMaterialLabel(a.TenantId, scan, Ct);
        Assert.Equal(changed.Product.Revision, latest.CatalogRevision);
        Assert.Equal(af.Label.VariantId, latest.VariantId);
        await ae.Retire(a.TenantId, changed.Product.Id, af.Label.VariantId, changed.Product.Revision, Ct);
        Assert.Equal(Failure.Unavailable, (await Assert.ThrowsAsync<ModuleException>(() =>
            ar.ReadExactMobileMaterialLabel(a.TenantId, scan, Ct))).Failure);
    }

    private sealed class ObserveSnapshot : DbCommandInterceptor
    {
        internal readonly TaskCompletionSource AtVariant = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Continue = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal DbTransaction? Transaction;
        internal int LabelReads, VariantReads;

        private static void Bounded(DbCommand command)
        {
            var limit = Regex.Match(command.CommandText, @"\bLIMIT\s+(@[A-Za-z0-9_]+|2)(?:\s|$)", RegexOptions.IgnoreCase);
            Assert.True(limit.Success);
            if (limit.Groups[1].Value != "2")
                Assert.Contains(command.Parameters.Cast<DbParameter>(), p =>
                    p.ParameterName.TrimStart('@') == limit.Groups[1].Value.TrimStart('@') && p.Value is int n && n == 2);
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            var sql = command.CommandText;
            if (sql.Contains("tracking_label", StringComparison.OrdinalIgnoreCase))
            {
                LabelReads++;
                Assert.Equal(1, LabelReads);
                Transaction = command.Transaction;
                Assert.NotNull(Transaction);
                Assert.Equal(IsolationLevel.RepeatableRead, Transaction!.IsolationLevel);
                Bounded(command);
            }
            else if (sql.Contains("variant", StringComparison.OrdinalIgnoreCase) &&
                     sql.Contains("product", StringComparison.OrdinalIgnoreCase))
            {
                VariantReads++;
                Assert.Equal(1, LabelReads);
                Assert.Equal(1, VariantReads);
                Assert.Same(Transaction, command.Transaction);
                Bounded(command);
                AtVariant.TrySetResult();
                await Continue.Task.WaitAsync(TimeSpan.FromSeconds(25), cancellationToken);
            }
            return result;
        }
    }

    [Fact]
    public async Task ActualRepeatableReadKeepsBothQueriesOnOneSnapshotDuringCommittedRetirement()
    {
        var connection = Connection();
        var actor = Actor(Guid.NewGuid(), true);
        await using var writer = Context(connection);
        var edits = new CatalogService(writer, new Gate(actor));
        var fixture = await Seed(edits, actor.TenantId, "C-only");
        var observer = new ObserveSnapshot();
        await using var reader = Context(connection, observer);
        var reads = new CatalogService(reader, new Gate(Actor(actor.TenantId)));
        var scan = new Scan("barcode", fixture.Label.Barcode);
        var pending = reads.ReadExactMobileMaterialLabel(actor.TenantId, scan, Ct);
        try
        {
            var ready = await Task.WhenAny(pending, observer.AtVariant.Task).WaitAsync(TimeSpan.FromSeconds(15), Ct);
            if (ready == pending)
            {
                await pending;
                throw new InvalidOperationException("Variant barrier was not reached.");
            }
            await edits.Retire(actor.TenantId, fixture.Product.Product.Id,
                fixture.Label.VariantId, fixture.Product.Product.Revision, Ct);
        }
        catch
        {
            observer.Continue.TrySetResult();
            // No abandoned held command if a writer/assertion fails. The
            // private harness also has a finite process deadline.
            try { await pending.WaitAsync(TimeSpan.FromSeconds(15), Ct); }
            catch (Exception) { }
            throw;
        }
        finally
        {
            observer.Continue.TrySetResult();
        }
        var original = await pending.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        // The coherent older observation is not live authority. A fresh
        // transaction must no longer accept this exact retired label.
        Assert.Equal(fixture.Product.Product.Revision, original.CatalogRevision);
        Assert.Equal(fixture.Label, original.Label);
        Assert.Equal(1, observer.LabelReads);
        Assert.Equal(1, observer.VariantReads);
        await using var fresh = Context(connection);
        var current = new CatalogService(fresh, new Gate(Actor(actor.TenantId)));
        Assert.Equal(Failure.Unavailable, (await Assert.ThrowsAsync<ModuleException>(() =>
            current.ReadExactMobileMaterialLabel(actor.TenantId, scan, Ct))).Failure);
    }
}
