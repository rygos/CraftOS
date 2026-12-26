using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static CraftOS.Context.ModuleException;
using NumberPattern = CraftOS.Catalog.AssemblyNumberPattern;

namespace CraftOS.Catalog;

public sealed partial class CatalogService
{
    // One lock per existing tenant-wide unique index. Multiple locks always follow this order.
    private const string MakerKind = "manufacturer", GroupKind = "group", ProductKind = "product";
    private static readonly string[] DirectoryKinds = [MakerKind, GroupKind, ProductKind];
    private sealed record StoredSeries(string Kind, long Revision, string Mode, string Pattern, int Digits, long Next);
    private sealed record CreationReceipt(Guid SubjectId, string Digest);

    private static bool CanConfigureDirectory(ModuleActor actor) => actor.Owner && CanEdit(actor);

    private async Task DirectoryAction(string action, CancellationToken ct) =>
        await db.Database.ExecuteSqlAsync($"SELECT pg_catalog.set_config('craftos.directory_action', {action}, true)", ct);

    // The local timeout covers the advisory lock and every subsequent row lock, including
    // the trigger on SaveChanges and the referenced-only floors checked at import commit.
    private static async Task<T> DirectoryWrite<T>(Task<T> transaction)
    {
        try
        {
            return await transaction;
        }
        catch (Exception e) when (e.GetBaseException() is PostgresException { SqlState: PostgresErrorCodes.LockNotAvailable })
        {
            throw Conflict();
        }
    }

    // PostgreSQL may abort an already approved insert because another serializable
    // transaction read the same index pages. Retry only an observed 40001 from that
    // write, after RunScoped has rolled it back and cleared the change tracker. Never
    // retry an unknown commit outcome, a timeout, a stale floor or invalid evidence.
    private sealed class ImportAttempt
    {
        private bool serializationFailure;
        private (Guid Tenant, Guid User, Guid Membership)? identity;

        public static async Task<T> Run<T>(Func<ImportAttempt, Task<T>> import, CancellationToken ct)
        {
            var attempt = new ImportAttempt();
            try { return await DirectoryWrite(import(attempt)); }
            catch (ModuleException e) when (attempt.serializationFailure && e.Failure == Failure.Conflict)
            {
                ct.ThrowIfCancellationRequested();
                // A fresh transaction repeats authorization, plan and the same ticket check.
                return await DirectoryWrite(import(attempt));
            }
        }

        public async Task Store(ModuleActor actor, Func<Task> write)
        {
            var current = (actor.TenantId, actor.UserId, actor.MembershipId);
            if (identity is { } original && original != current) throw Conflict();
            identity = current;
            try { await write(); }
            catch (Exception e) when (e.GetBaseException() is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
            {
                serializationFailure = true;
                throw;
            }
        }
    }

    private async Task NumberLock(Guid tenant, string kind, CancellationToken ct)
    {
        if (!DirectoryKinds.Contains(kind)) throw Invalid();
        await db.Database.ExecuteSqlAsync($"""
            SELECT pg_catalog.set_config('lock_timeout', '5s', true);
            SELECT pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtext('craftos.catalog.directory'),
                pg_catalog.hashtext({tenant.ToString("N") + "/" + kind}))
            """, ct);
    }

    private Task<Dictionary<string, StoredSeries>> DirectorySettings(Guid tenant, CancellationToken ct) =>
        db.Database.SqlQuery<StoredSeries>($"""
            SELECT f.kind AS "Kind", f.revision AS "Revision", e.mode AS "Mode", e.pattern AS "Pattern",
                   e.digits AS "Digits", f.next AS "Next"
            FROM catalog.directory_series_floor f
            JOIN catalog.directory_series_edition e USING (tenant_id,kind,revision)
            WHERE f.tenant_id = {tenant}
            """).ToDictionaryAsync(x => x.Kind, ct);

    private static DirectorySeries Describe(string kind, StoredSeries? state, bool canChange)
    {
        if (state is null)
        {
            var prefix = kind switch { ProductKind => "A", MakerKind => "H", GroupKind => "G", _ => throw Invalid() };
            return new(kind, 0, "manual", prefix + "-{NR}", 6, 1, null, canChange);
        }
        var example = state.Mode == "automatic" && state.Next <= NumberPattern.Maximum
            ? NumberPattern.Parse(state.Pattern, state.Digits).Format(state.Next) : null;
        return new(kind, state.Revision, state.Mode, state.Pattern, state.Digits, state.Next, example, canChange);
    }

    public Task<DirectorySeries[]> NumberSeries(Guid tenantId, CancellationToken ct) =>
        Query(tenantId, async actor =>
        {
            await DirectoryAction("read", ct);
            var settings = await DirectorySettings(tenantId, ct);
            return DirectoryKinds.Select(kind => Describe(kind, settings.GetValueOrDefault(kind),
                CanConfigureDirectory(actor))).ToArray();
        }, ct);

    private Task<T> WithDirectorySetting<T>(Guid tenant, string kind, SetDirectorySeries input,
        Func<ModuleActor, NumberPattern, StoredSeries?, Task<T>> action, CancellationToken ct) =>
        DirectoryWrite(db.RunScoped(gate, tenant, "catalog.edit", CanConfigureDirectory, async actor =>
        {
            if (input.Mode is not ("manual" or "automatic") || input.Revision < 0 ||
                input.First is < 1 or > NumberPattern.Exhausted) throw Invalid();
            var pattern = NumberPattern.Parse(input.Pattern, input.Digits);
            await DirectoryAction("configure", ct);
            await NumberLock(tenant, kind, ct);
            var state = (await DirectorySettings(tenant, ct)).GetValueOrDefault(kind);
            if ((state?.Revision ?? 0) != input.Revision) throw Conflict();
            return await action(actor, pattern, state);
        }, ct, IsolationLevel.ReadCommitted));

    public Task<DirectorySeriesPreview> PreviewSeries(Guid tenantId, string kind, SetDirectorySeries input,
        CancellationToken ct) => WithDirectorySetting(tenantId, kind, input, async (_, pattern, state) =>
    {
        var current = state?.Next ?? 1;
        var minimum = current;
        if (state?.Pattern != pattern.Pattern || state.Digits != pattern.Digits)
        {
            var maximum = await db.Database.SqlQuery<long>($"""
                SELECT catalog.directory_maximum({tenantId}, {kind}, {pattern.Pattern}, {pattern.Digits}) AS "Value"
                """).SingleAsync(ct);
            minimum = Math.Max(current, maximum + 1);
        }
        var next = Math.Max(minimum, input.First ?? minimum);
        if (next == NumberPattern.Exhausted && minimum != next) throw Invalid();
        var example = input.Mode == "automatic" && next <= NumberPattern.Maximum ? pattern.Format(next) : null;
        return new DirectorySeriesPreview(input.Revision, current, minimum, next, example);
    }, ct);

    public Task<DirectorySeries> ConfigureSeries(Guid tenantId, string kind, SetDirectorySeries input,
        CancellationToken ct) => WithDirectorySetting(tenantId, kind, input, async (actor, pattern, state) =>
    {
        if (!input.Confirmed || input.ExpectedNext is null || input.First is not long first) throw Invalid();
        if (input.ExpectedNext != (state?.Next ?? 1) || first < input.ExpectedNext ||
            input.Mode == "automatic" && first > NumberPattern.Maximum || input.Revision == long.MaxValue) throw Conflict();
        var reason = CatalogRules.Text(input.Reason, 240);
        var revision = input.Revision + 1;
        // The database checks the actual historical maximum and installs the floor in this same statement.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO catalog.directory_series_edition
                (tenant_id,kind,revision,mode,pattern,digits,previous_next,start_floor,actor_id,membership_id,reason)
            VALUES ({tenantId},{kind},{revision},{input.Mode},{pattern.Pattern},{pattern.Digits},
                    {input.ExpectedNext.Value},{first},{actor.UserId},{actor.MembershipId},{reason})
            """, ct);
        return Describe(kind, new(kind, revision, input.Mode!, pattern.Pattern, pattern.Digits, first), true);
    }, ct);

    private Task<T> CreateNumbered<T>(Guid tenant, string kind, string? number, Guid? requestId, long? settingsRevision,
        object input, Func<Guid, Task<T>> read, Func<ModuleActor, string, Task<T>> create, CancellationToken ct) =>
        DirectoryWrite(db.RunScoped(gate, tenant, "catalog.edit", CanEdit, async actor =>
        {
            if (requestId == Guid.Empty || settingsRevision < 0) throw Invalid();
            await DirectoryAction("direct", ct);
            await NumberLock(tenant, kind, ct);
            if (requestId is Guid request)
            {
                var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
                await db.Database.ExecuteSqlAsync($"""
                    SELECT pg_catalog.set_config('craftos.directory_kind',{kind},true),
                           pg_catalog.set_config('craftos.directory_request',{request.ToString()},true)
                    """, ct);
                var receipt = await db.Database.SqlQuery<CreationReceipt>($"""
                    SELECT subject_id AS "SubjectId", digest AS "Digest" FROM catalog.directory_create_receipt
                    WHERE tenant_id={tenant} AND kind={kind} AND request_id={request}
                    """).SingleOrDefaultAsync(ct);
                if (receipt != null)
                {
                    if (receipt.Digest != digest) throw Conflict();
                    return await read(receipt.SubjectId);
                }
                await db.Database.ExecuteSqlAsync($"""
                    SELECT pg_catalog.set_config('craftos.directory_digest',{digest},true)
                    """, ct);
            }
            var state = (await DirectorySettings(tenant, ct)).GetValueOrDefault(kind);
            var revision = state?.Revision ?? 0;
            if (settingsRevision is not null && settingsRevision != revision) throw Conflict();
            var automatic = state?.Mode == "automatic";
            if (automatic && settingsRevision is null) throw Invalid();
            // The existing format helpers operate only on values. They have no access to
            // assembly storage, scopes or configuration.
            var candidate = AssemblyNumberSeriesRules.Preview(revision,
                automatic ? AssemblyNumberMode.Automatic : AssemblyNumberMode.Manual,
                state is null ? null : NumberPattern.Parse(state.Pattern, state.Digits), state?.Next ?? 1,
                number, requestId);
            return await create(actor, candidate.Number);
        }, ct, IsolationLevel.ReadCommitted));

    private static DirectoryContinuation? Continuation(StoredSeries? state, IEnumerable<string> numbers)
    {
        if (state is null) return null;
        var pattern = NumberPattern.Parse(state.Pattern, state.Digits);
        return new(state.Kind, state.Revision, state.Next, numbers.Aggregate(state.Next, pattern.Observe));
    }

    // Serializable imports can have a snapshot older than their advisory lock. Lock even a
    // referenced-only directory's floor and materialize an absent one on commit, never on preview.
    // A racing first configuration or advance must then raise 40001, just like a stale edition.
    private async Task CheckImportStand(Guid tenant, IEnumerable<string> kinds, CancellationToken ct)
    {
        foreach (var kind in kinds)
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO catalog.directory_series_floor (tenant_id,kind,next)
                VALUES ({tenant},{kind},1) ON CONFLICT DO NOTHING;
                SELECT next FROM catalog.directory_series_floor
                 WHERE tenant_id={tenant} AND kind={kind} FOR UPDATE
                """, ct);
    }
}
