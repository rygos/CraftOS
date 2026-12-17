using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Tenancy.Contracts.V1.OrganizationChange;

namespace CraftOS.Tenancy;

public sealed partial class TenantService : IInitialConfiguration
{
    public Task<SetupState> Configure(Guid tenantId, SetupChange? change, CancellationToken ct) =>
        InTransaction(async () =>
        {
            var tenant = await Load(tenantId, change is not null, ct);
            if (actor.TokenMembershipId is not null || tenant.CreatorId != actor.UserId)
                throw new TenantException(Reason.Forbidden);
            var draft = await Draft(tenantId, ct);
            var existing = await db.Set<Company>().AnyAsync(c => c.TenantId == tenantId, ct);
            if (change is null) return Snapshot(draft, existing);
            if (existing)
            {
                if (change is SetupChange.Complete && draft?.CompanyId is not null && draft.FlowId == change.FlowId
                    && draft.Version - 1 == change.Version) return Snapshot(draft, true);
                throw new TenantException(Reason.Conflict);
            }
            if (change is SetupChange.Complete)
            {
                if (draft?.BranchCode is null || draft.FlowId != change.FlowId || draft.Version != change.Version)
                    throw new TenantException(Reason.Conflict);
                await CompleteSetup(tenant, draft, ct);
                return Snapshot(draft, true);
            }

            var first = change is SetupChange.Company { FlowId: null, Version: 0 };
            if (!first && (draft is null || change.FlowId != draft.FlowId))
                throw new TenantException(Reason.Conflict);
            var current = draft ?? new SetupDraft(tenantId, actor.UserId, Guid.CreateVersion7(), 0, null,
                null, null, null, null, false, null);
            var next = change switch
            {
                SetupChange.Company c => current with
                {
                    CompanyName = Normalize(c.Name), LegalForm = Normalize(c.LegalForm), Seat = Normalize(c.Seat)
                },
                SetupChange.Branch b when !b.EnableNumbering || features.Licensed(tenantId, current.FlowId, "M36") =>
                    current with { BranchName = Normalize(b.Name), BranchCode = BranchCode(b.Code), EnableNumbering = b.EnableNumbering },
                SetupChange.Branch => throw new TenantException(Reason.Forbidden),
                _ => throw new TenantException(Reason.Invalid)
            };
            if (current == next && (current.Version == change.Version || current.Version - 1 == change.Version))
                return Snapshot(current, false);
            if (change.Version != current.Version) throw new TenantException(Reason.Conflict);

            next = next with { Version = checked(current.Version + 1) };
            if (draft is null) db.Add(next);
            else db.Entry(draft).CurrentValues.SetValues(next);
            Advance(tenant, tenant.Revision);
            Record(tenant, change is SetupChange.Company ? "setup.company" : "setup.branch", next.FlowId);
            await db.SaveChangesAsync(ct);
            return Snapshot(next, false);
        }, ct);

    private Task<SetupDraft?> Draft(Guid tenantId, CancellationToken ct) =>
        db.Set<SetupDraft>().SingleOrDefaultAsync(d => d.TenantId == tenantId && d.ActorId == actor.UserId, ct);

    private SetupState Snapshot(SetupDraft? draft, bool existing)
    {
        if (existing && draft?.CompanyId is null) draft = null;
        return new(existing, draft?.FlowId, draft?.Version ?? 0, draft?.CompanyName, draft?.LegalForm, draft?.Seat,
            draft?.BranchName, draft?.BranchCode, draft?.EnableNumbering ?? false,
            !existing && draft is not null && features.Licensed(draft.TenantId, draft.FlowId, "M36"), draft?.CompanyId);
    }

    private async Task CompleteSetup(Tenant tenant, SetupDraft draft, CancellationToken ct)
    {
        // The intermediate saves let the ordinary company and license checks read the pending rows in this transaction.
        Advance(tenant, tenant.Revision);
        var id = await WriteCompany(tenant, new SaveCompany(null, draft.CompanyName, null, draft.LegalForm, draft.Seat),
            ct, draft.FlowId);
        await db.SaveChangesAsync(ct);
        Advance(tenant, tenant.Revision);
        await WriteBranch(tenant, new SaveBranch(id, null, draft.BranchCode, draft.BranchName), ct);
        if (draft.EnableNumbering)
        {
            Advance(tenant, tenant.Revision);
            await WriteModule(tenant, id, "M36", true, ct);
        }
        Advance(tenant, tenant.Revision);
        db.Entry(draft).CurrentValues.SetValues(draft.Close(id));
        Record(tenant, "setup.completed", draft.FlowId, id);
        await db.SaveChangesAsync(ct);
    }
}
