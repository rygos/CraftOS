using System.Text.Json;
using CraftOS.Projects.Contracts.V1;
using static CraftOS.Projects.ContractRules;

namespace CraftOS.Projects;

internal sealed record CanceledChange(Guid ChangeId, string Reason);
internal sealed record PostedChange(ChangeSheet Sheet, string Digest);
internal sealed record DatedPayout(Guid HoldId, DateOnly On, string Reference);
internal sealed record ReleasedRetention(Guid HoldId, Guid? GuaranteeId, string Reference);
internal sealed record ReturnedGuarantee(Guid GuaranteeId, string Reference);

internal sealed class ContractHistory
{
    public long Revision { get; private set; }
    public List<ContractVersion> Versions { get; } = [];
    public List<ChangeRecord> Changes { get; } = [];
    public ContractVersion? Current => Versions.LastOrDefault();
    public ChangeRecord? Open => Changes.LastOrDefault() is { Status: "pending" or "draft" } last ? last : null;
    public SecurityLedger Ledger { get; } = new();

    internal static T Read<T>(ContractEntry row) where T : class =>
        JsonSerializer.Deserialize<T>(row.Content) ?? throw Corrupt();

    public void Apply(ContractEntry row)
    {
        if (row.Revision != Revision + 1) throw Corrupt();
        Revision = row.Revision;
        var open = Open;
        switch (row.Kind)
        {
            case "base":
                if (Current != null || Revision != 1) throw Corrupt();
                Versions.Add(Read<ContractVersion>(row));
                break;
            case "draft":
                var draft = Read<ChangeRecord>(row);
                if (open != null || Current?.Id != draft.BaseId || Digest(draft.Sheet) != draft.Digest)
                    throw Corrupt();
                Changes.Add(draft);
                break;
            case "send":
                var posted = Read<PostedChange>(row);
                if (open?.Status != "draft" || open.Digest != posted.Digest || Digest(posted.Sheet) != posted.Digest)
                    throw Corrupt();
                Changes[^1] = open with { Status = "pending", SentAt = row.OccurredAt, SentBy = row.ActorId,
                    RecipientId = row.RecipientId, GrantId = row.GrantId };
                break;
            case "withdraw":
                var stopped = Read<CanceledChange>(row);
                if (open == null || open.Sheet.Id != stopped.ChangeId || open.GrantId != row.GrantId) throw Corrupt();
                Changes[^1] = open with { Status = "withdrawn", WithdrawnBy = row.ActorId,
                    WithdrawnAt = row.OccurredAt, WithdrawReason = stopped.Reason };
                break;
            case "decision":
                var answer = Read<ChangeAnswer>(row);
                if (open?.Status != "pending" || open.RecipientId != row.ActorId || open.GrantId != row.GrantId ||
                    open.Sheet.Id != answer.ChangeId || open.Digest != answer.Digest || Current?.Id != open.BaseId)
                    throw Corrupt();
                Changes[^1] = open with { Status = answer.Accepted ? "accepted" : "rejected", Answer = answer };
                if (answer.Accepted)
                    Versions.Add(new(row.EntryId, Current.Number + 1, Current.Id, open.Sheet.Title, open.Sheet.Proposed,
                        row.OccurredAt, row.ActorId, open.Sheet.Id));
                break;
            default:
                if (Current == null || open?.Status == "pending") throw Corrupt();
                Ledger.Apply(row);
                break;
        }
    }

    public ContractFile View(OrderEntry order, ContractAccess access, DateOnly today) =>
        new(order, Revision, access, Versions.ToArray(), Changes.ToArray(),
            access.Securities && Current != null ? Ledger.Balance(today, Current.Work.Net) : null);
}
