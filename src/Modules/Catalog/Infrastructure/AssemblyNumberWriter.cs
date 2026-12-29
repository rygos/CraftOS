using System.Security.Cryptography;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

public sealed partial class CatalogService
{
    private sealed record AssemblyNumberState(long? SettingsRevision, long Fence, long Floor,
        string? Mode, string? Pattern, int? Digits);
    private sealed record AssemblyCreationPin(Guid HeadId, Guid VersionId, Guid ClaimId, string Kind, string Number, byte[] Digest);

    // Every Create (even unconfigured manual) uses the same tenant/type lock.
    // RunScoped retains RepeatableRead: if a waiter has an old snapshot, the
    // ledger write fence or uniqueness yields a conflict, not a stale commit.
    private Task LockAssemblyNumbers(Guid tenant, CancellationToken ct) => db.Database.ExecuteSqlAsync(
        $"SELECT pg_advisory_xact_lock(hashtext('craftos.catalog.assembly_numbers'),hashtext({tenant.ToString("N")}))", ct);

    private Task AllocateAssemblyNumbers(CancellationToken ct) => db.Database.ExecuteSqlRawAsync(
        "SELECT set_config('craftos.assembly_numbers','allocate',true)", ct);

    private async Task<AssemblyNumberState> CurrentAssemblyNumbers(Guid tenant, CancellationToken ct)
    {
        var current = await db.Database.SqlQuery<AssemblyNumberState>($"""
            SELECT f.settings_revision AS "SettingsRevision",f.fence_revision AS "Fence",f.next_value AS "Floor",
                e.mode AS "Mode",e.pattern AS "Pattern",e.digits AS "Digits"
            FROM catalog.assembly_number_floor f LEFT JOIN catalog.assembly_number_edition e
                ON e.tenant_id=f.tenant_id AND e.revision=f.settings_revision
            WHERE f.tenant_id={tenant}
            """).SingleOrDefaultAsync(ct);
        if (current is null) return new(null, 0, 1, null, null, null);
        if (current.Fence is < 1 or long.MaxValue ||
            current.Floor is < 1 or > AssemblyNumberPattern.Exhausted ||
            (current.SettingsRevision is null
                ? current.Floor != 1 || current.Mode is not null || current.Pattern is not null || current.Digits is not null
                : current.SettingsRevision <= 0 || current.Mode is not ("manual" or "automatic") ||
                  current.Pattern is null || current.Digits is null)) throw Conflict();
        return current;
    }

    private async Task<AssemblyView?> AssemblyCreationReplay(Guid tenant, ModuleActor actor,
        AssemblyCreationIntent intent, byte[]? digest, CancellationToken ct)
    {
        if (intent.RequestId is not Guid request) return null;
        if (digest is not { Length: 32 }) throw Invalid();
        var saved = await db.Database.SqlQuery<AssemblyCreationPin>($"""
            SELECT r.head_id AS "HeadId",r.first_version_id AS "VersionId",r.claim_id AS "ClaimId",
                r.kind AS "Kind",c.number AS "Number",r.digest AS "Digest"
            FROM catalog.assembly_create_receipt r JOIN catalog.assembly_number_claim c
                ON c.tenant_id=r.tenant_id AND c.id=r.claim_id AND c.head_id=r.head_id
                AND c.first_version_id=r.first_version_id AND c.actor_id=r.actor_id
                AND c.membership_id=r.membership_id AND c.request_id=r.request_id AND c.kind=r.kind
            JOIN catalog.assembly_head h ON h.tenant_id=c.tenant_id AND h.id=c.head_id
                AND h.number_claim_id=c.id AND h.number=c.number AND h.actor_id=c.actor_id AND h.kind=c.kind
            WHERE r.tenant_id={tenant} AND r.actor_id={actor.UserId}
                AND r.membership_id={actor.MembershipId} AND r.request_id={request}
            """).SingleOrDefaultAsync(ct);
        if (saved is null) return null;
        if (saved.ClaimId == Guid.Empty || saved.Kind != intent.Kind || saved.Digest.Length != 32 ||
            !CryptographicOperations.FixedTimeEquals(saved.Digest, digest)) throw Conflict();

        // The current subtype right already authorized this request. Historical
        // replay does not run publication validation on an old edition (e.g.
        // an initially valid part may have been retired). No version/floor write.
        var edition = await Version(tenant, saved.HeadId, saved.VersionId, ct);
        if (edition.Revision != 1 || edition.ActorId != actor.UserId) throw Conflict();
        var view = await AssemblyDetail(edition, false, ct);
        if (view.Item.Id != saved.HeadId || view.Item.EditionId != saved.VersionId ||
            view.Item.Number != saved.Number || view.Item.Kind != saved.Kind || !intent.MatchesOriginal(view)) throw Conflict();
        return view;
    }

    // Called only inside existing AssemblyScope after AuthorizeAssembly.
    // Configuration write authority is deliberately not added in this slice.
    private async Task<AssemblyView> CreateNumberedAssembly(Guid tenant, NewAssembly input, ModuleActor actor, CancellationToken ct)
    {
        var intent = AssemblyCreationIntent.Parse(input);
        var digest = intent.RequestId.HasValue ? intent.Digest(tenant, actor.UserId, actor.MembershipId) : null;
        await AllocateAssemblyNumbers(ct);
        await LockAssemblyNumbers(tenant, ct);
        if (await AssemblyCreationReplay(tenant, actor, intent, digest, ct) is { } replay) return replay;

        var current = await CurrentAssemblyNumbers(tenant, ct);
        var revision = current.SettingsRevision ?? 0;
        var mode = current.Mode == "automatic" ? AssemblyNumberMode.Automatic : AssemblyNumberMode.Manual;
        // A pre-configuration manual client may omit the expected revision.
        // All auto allocations need an explicit current settings revision.
        if (intent.NumberSeriesRevision is long expected && expected != revision ||
            mode == AssemblyNumberMode.Automatic && intent.NumberSeriesRevision is null) throw Conflict();
        AssemblyNumberPattern? pattern = null;
        if (revision > 0)
        {
            try { pattern = AssemblyNumberPattern.Parse(current.Pattern, current.Digits!.Value); }
            catch (ModuleException) { throw Conflict(); }
        }
        var plan = AssemblyNumberSeriesRules.Preview(revision, mode, pattern, current.Floor, intent.Number, intent.RequestId);
        if (await Heads(tenant).AnyAsync(h => h.Number == plan.Number, ct)) throw Conflict();

        // The raw head INSERT checks the immediate composite PriceBasis FK.
        // Preserve the scoped missing/retired/unit responses before any write.
        await ValidateAssemblyVariant(tenant, intent.VariantId, intent.Unit, ct);

        var claim = Guid.CreateVersion7();
        // Pin original chronology to the database clock used by the ledger
        // guard, not a potentially skewed separate web-host clock. Revise
        // retains the existing timestamp behavior.
        var now = await db.Database.SqlQueryRaw<DateTime>("SELECT clock_timestamp() AS \"Value\"").SingleAsync(ct);
        var head = new AssemblyHead(tenant, Guid.CreateVersion7(), plan.Number, intent.Unit, intent.Kind,
            intent.VariantId, actor.UserId, now);
        // Keep the new private marker outside the old EF model. Insert the
        // complete head, then reuse the existing first-edition/graph writer;
        // the deferred reverse FK requires the exact claim before commit.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO catalog.assembly_head(tenant_id,id,number,unit,kind,variant_id,actor_id,occurred_at,number_claim_id)
            VALUES ({tenant},{head.Id},{head.Number},{head.Unit},{head.Kind},{head.VariantId},{head.ActorId},{head.OccurredAt},{claim})
            """, ct);
        var view = await WriteVersion(head, 1, intent.Contents(), actor, ct, now);
        if (view.Item.Id != head.Id || view.Item.Revision != 1 || view.Item.Number != plan.Number || !intent.MatchesOriginal(view)) throw Conflict();

        var origin = mode == AssemblyNumberMode.Automatic ? "automatic" : "manual";
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO catalog.assembly_number_claim(tenant_id,id,head_id,number,kind,actor_id,membership_id,
                first_version_id,origin,settings_revision,sequence_value,request_id,prior_fence,fence_revision,
                prior_floor,next_floor,occurred_at)
            VALUES ({tenant},{claim},{head.Id},{head.Number},{head.Kind},{actor.UserId},{actor.MembershipId},
                {view.Item.EditionId},{origin},{current.SettingsRevision},{plan.Sequence},{intent.RequestId},
                {current.Fence},{checked(current.Fence+1)},{current.Floor},{plan.Next},clock_timestamp())
            """, ct);
        // The sole nested ledger trigger already performed the exact floor
        // transition. The reverse receipt FK is deferred, so all effects
        // roll back if the required request receipt cannot be inserted.
        if (intent.RequestId is Guid request)
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO catalog.assembly_create_receipt(tenant_id,actor_id,membership_id,request_id,claim_id,
                    head_id,first_version_id,kind,digest)
                VALUES ({tenant},{actor.UserId},{actor.MembershipId},{request},{claim},{head.Id},{view.Item.EditionId},
                    {head.Kind},{digest!})
                """, ct);
        }
        return view;
    }
}
