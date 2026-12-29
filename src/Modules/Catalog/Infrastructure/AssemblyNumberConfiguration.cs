using System.Security.Cryptography;
using System.Text;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

public sealed partial class CatalogService : IAssemblyNumberSeries
{
    private sealed record AssemblySeriesPlan(AssemblyNumberConfiguration Configuration, long? History,
        AssemblyNumberSeriesPreview Preview);

    // TenantGate deliberately represents the creator with effective owner
    // rights and no separately assignable member permission policy. The new
    // central configuration authority is the existing tenant creator only,
    // not the conjunction of ordinary compose/measure grants for a member.
    internal static bool CanConfigureAssemblyNumbers(ModuleActor actor) => actor.Owner;

    private static void RequireAssemblyNumberOwner(ModuleActor actor)
    {
        if (!CanConfigureAssemblyNumbers(actor)) throw Forbidden();
    }

    private static string AssemblyMode(AssemblyNumberMode mode) => mode == AssemblyNumberMode.Automatic ? "automatic" : "manual";

    private async Task SetAssemblyNumberAccess(string operation, CancellationToken ct) =>
        await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.assembly_numbers',{operation},true)", ct);

    private Task<T> AssemblyNumberAdministration<T>(Guid tenant, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
        AssemblyScope(tenant, true, async actor =>
        {
            RequireAssemblyNumberOwner(actor);
            // Keep the existing assembly_scope=read from AssemblyScope. Even
            // the configuration write path cannot insert assembly heads.
            await SetAssemblyNumberAccess("config", ct);
            await db.Database.ExecuteSqlRawAsync("SELECT set_config('statement_timeout','15s',true)", ct);
            try
            {
                await LockAssemblyNumbers(tenant, ct);
                return await action(actor);
            }
            catch (Exception e) when (e.GetBaseException() is PostgresException { SqlState: "57014" } && !ct.IsCancellationRequested)
            {
                throw Unavailable();
            }
        }, ct);

    public Task<AssemblyNumberSeriesView> NumberSeries(Guid tenantId, CancellationToken ct) =>
        AssemblyScope(tenantId, false, async actor =>
        {
            await SetAssemblyNumberAccess("read", ct);
            return NumberSeriesView(actor, await CurrentAssemblyNumbers(tenantId, ct));
        }, ct);

    private static AssemblyNumberSeriesView NumberSeriesView(ModuleActor actor, AssemblyNumberState state)
    {
        var mode = state.Mode ?? "manual";
        var revision = state.SettingsRevision ?? 0;
        // A regular assembly reader needs mode/revision for creating items,
        // not an administrative floor/pattern or history preview.
        if (!CanConfigureAssemblyNumbers(actor))
            return new("assembly", revision, mode, null, null, null, null, false);
        if (revision == 0) return new("assembly", 0, "manual", "BG/{NR}", 6, 1, null, true);
        AssemblyNumberPattern pattern;
        try { pattern = AssemblyNumberPattern.Parse(state.Pattern, state.Digits!.Value); }
        catch (ModuleException) { throw Unavailable(); }
        return new("assembly", revision, mode, pattern.Pattern, pattern.Digits, state.Floor,
            mode == "automatic" && state.Floor <= AssemblyNumberPattern.Maximum ? pattern.Format(state.Floor) : null, true);
    }

    public Task<AssemblyNumberSeriesPreview> PreviewNumberSeries(Guid tenantId, SetAssemblyNumberSeries input, CancellationToken ct) =>
        AssemblyNumberAdministration(tenantId, async actor =>
        {
            var state = await CurrentAssemblyNumbers(tenantId, ct);
            return (await AssemblyConfigurationPlan(tenantId, input, actor, state, ct)).Preview;
        }, ct);

    public Task<AssemblyNumberSeriesView> ConfigureNumberSeries(Guid tenantId, SetAssemblyNumberSeries input, CancellationToken ct) =>
        AssemblyNumberAdministration(tenantId, async actor =>
        {
            var state = await CurrentAssemblyNumbers(tenantId, ct);
            var plan = await AssemblyConfigurationPlan(tenantId, input, actor, state, ct);
            var config = plan.Configuration;
            var reason = CatalogRules.Text(input.Reason, 240);
            if (input.PreviewToken is not { Length: 64 } token || token != plan.Preview.Token ||
                config.Mode == AssemblyNumberMode.Automatic && config.Next == AssemblyNumberPattern.Exhausted) throw Conflict();

            // The immutable edition trigger is the only protected write to the
            // floor. It independently recomputes the actual historical maximum
            // and conflicts on a stale RepeatableRead snapshot.
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO catalog.assembly_number_edition(tenant_id,revision,previous_revision,mode,pattern,digits,
                    requested_first,historical_maximum,prior_fence,fence_revision,prior_floor,next_floor,
                    actor_id,membership_id,reason,occurred_at)
                VALUES ({tenantId},{config.Revision},{state.SettingsRevision},{AssemblyMode(config.Mode)},
                    {config.Pattern.Pattern},{config.Pattern.Digits},{input.First},{plan.History},
                    {state.Fence},{checked(state.Fence+1)},{state.Floor},{config.Next},
                    {actor.UserId},{actor.MembershipId},{reason},clock_timestamp())
                """, ct);
            return NumberSeriesView(actor, await CurrentAssemblyNumbers(tenantId, ct));
        }, ct);

    private async Task<AssemblySeriesPlan> AssemblyConfigurationPlan(Guid tenant, SetAssemblyNumberSeries input,
        ModuleActor actor, AssemblyNumberState state, CancellationToken ct)
    {
        var revision = state.SettingsRevision ?? 0;
        if (input.Revision != revision) throw Conflict();
        var mode = input.Mode switch
        {
            "manual" => AssemblyNumberMode.Manual,
            "automatic" => AssemblyNumberMode.Automatic,
            _ => throw Invalid()
        };
        var pattern = AssemblyNumberPattern.Parse(input.Pattern, input.Digits);
        // Only configuration scans old/new heads, via a bounded server-side
        // aggregate on the existing tenant scope. No materialized full roster,
        // no per-number search and no untrusted supplied maximum.
        var history = await db.Database.SqlQuery<long?>($"""
            SELECT max(catalog.assembly_number_exact({pattern.Pattern},{pattern.Digits},number)) AS "Value"
            FROM catalog.assembly_head WHERE tenant_id={tenant}
            """).SingleAsync(ct);
        var config = AssemblyNumberSeriesRules.Configure(input.Revision, revision,
            state.Floor, mode, pattern.Pattern, pattern.Digits, input.First, history);
        var minimum = Math.Max(state.Floor, history is long h ? h + 1 : 1);
        var token = AssemblyConfigurationToken(tenant, actor.UserId, actor.MembershipId, revision,
            state.Fence, state.Floor, config, input.First, history);
        var example = mode == AssemblyNumberMode.Automatic && config.Next <= AssemblyNumberPattern.Maximum
            ? config.Pattern.Format(config.Next) : null;
        return new(config, history, new(revision, minimum, config.Next, example, token));
    }

    // Preview is an equality check, not a reservation or bearer grant. Bind
    // scope, the actual observed fence/floor/history and the proposed settings
    // with an unambiguous length-prefixed versioned encoding. The creator
    // and current tenant context are checked independently for every commit.
    internal static string AssemblyConfigurationToken(Guid tenant, Guid actor, Guid membership, long revision,
        long fence, long floor, AssemblyNumberConfiguration config, long? first, long? history)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true);
        void Optional(long? value)
        {
            writer.Write(value.HasValue);
            if (value is long number) writer.Write(number);
        }
        writer.Write("CraftOS assembly number configuration preview v1");
        writer.Write(tenant.ToString("D"));
        writer.Write(actor.ToString("D"));
        writer.Write(membership.ToString("D"));
        writer.Write(revision);
        writer.Write(fence);
        writer.Write(floor);
        writer.Write(config.Revision);
        writer.Write(AssemblyMode(config.Mode));
        writer.Write(config.Pattern.Pattern);
        writer.Write(config.Pattern.Digits);
        Optional(first);
        Optional(history);
        writer.Write(config.Next);
        writer.Flush();
        return Convert.ToHexString(SHA256.HashData(buffer.ToArray()));
    }
}
