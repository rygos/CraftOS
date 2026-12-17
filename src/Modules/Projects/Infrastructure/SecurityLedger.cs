using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using static CraftOS.Projects.ContractRules;
using static CraftOS.Projects.ContractHistory;

namespace CraftOS.Projects;

public static class RetentionRules
{
    public static bool Covers(ContractGuarantee guarantee, ContractRetention hold, DateOnly today) =>
        guarantee.HoldId == null && guarantee.Returned == null && guarantee.From <= today &&
        guarantee.Until >= today && guarantee.Until >= hold.Until && Number(guarantee.Amount) >= Number(hold.Amount);

    public static ContractBalance Calculate(DateOnly today, string net, ContractRetention[] holds,
        ContractGuarantee[] guarantees, ContractPayment[] payments)
    {
        var retained = holds.Where(h => h.Release == null).Sum(h => Number(h.Amount));
        var released = holds.Where(h => h.Release != null && h.Payout == null).Sum(h => Number(h.Amount));
        var collected = payments.Sum(p => Number(p.Amount)) + holds.Where(h => h.Payout != null).Sum(h => Number(h.Amount));
        var open = Number(net) - retained - collected;
        if (open < released) throw Conflict();
        return new(today, net, Money(retained), Money(collected), Money(open), Money(released), holds, guarantees, payments);
    }
}

internal sealed class SecurityLedger
{
    private readonly Dictionary<Guid, ContractRetention> holds = [];
    private readonly Dictionary<Guid, ContractGuarantee> guarantees = [];
    private readonly List<ContractPayment> payments = [];
    public decimal Committed => holds.Values.Sum(h => Number(h.Amount)) + payments.Sum(p => Number(p.Amount));
    public ContractBalance Balance(DateOnly today, string net) =>
        RetentionRules.Calculate(today, net, holds.Values.ToArray(), guarantees.Values.ToArray(), payments.ToArray());

    public void Apply(ContractEntry row)
    {
        SecurityNote Note(string reference) => new(row.ActorId, row.OccurredAt, reference);
        switch (row.Kind)
        {
            case "hold":
                holds.Add(row.EntryId, Read<ContractRetention>(row));
                break;
            case "guarantee":
                guarantees.Add(row.EntryId, Read<ContractGuarantee>(row));
                break;
            case "receipt":
                payments.Add(Read<ContractPayment>(row));
                break;
            case "release":
                var release = Read<ReleasedRetention>(row);
                holds[release.HoldId] = holds[release.HoldId] with
                {
                    Release = Note(release.Reference), GuaranteeId = release.GuaranteeId
                };
                if (release.GuaranteeId is Guid id)
                    guarantees[id] = guarantees[id] with { HoldId = release.HoldId };
                break;
            case "payout":
                var payout = Read<DatedPayout>(row);
                holds[payout.HoldId] = holds[payout.HoldId] with { Payout = Note(payout.Reference), PaidOn = payout.On };
                break;
            case "return":
                var deed = Read<ReturnedGuarantee>(row);
                guarantees[deed.GuaranteeId] = guarantees[deed.GuaranteeId] with { Returned = Note(deed.Reference) };
                break;
            default:
                throw Corrupt();
        }
    }

    private ContractRetention Hold(Guid id) =>
        holds.TryGetValue(id, out var item) ? item : throw new CustomerException(CustomerError.NotFound);
    private ContractGuarantee Guarantee(Guid id) =>
        guarantees.TryGetValue(id, out var item) ? item : throw new CustomerException(CustomerError.NotFound);

    private string Payment(string? value, DateOnly on, DateOnly today)
    {
        if (on == default || on > today) throw Invalid();
        var reference = Text(value, 160);
        if (payments.Any(p => string.Equals(p.Receipt.Reference, reference, StringComparison.OrdinalIgnoreCase)) ||
            holds.Values.Any(h => string.Equals(h.Payout?.Reference, reference, StringComparison.OrdinalIgnoreCase)))
            throw Conflict();
        return reference;
    }

    public object Plan(ContractAction action, string net, Guid id, Guid actor, DateTime now, bool canReadDeeds)
    {
        var today = DateOnly.FromDateTime(now);
        string Available(string? amount)
        {
            var value = Positive(amount);
            if (Number(value) + Committed > Number(net)) throw Conflict();
            return value;
        }
        if (action.Hold is { } hold)
        {
            if (hold.From == default || hold.From > today || hold.Until < hold.From) throw Invalid();
            var reference = Text(hold.Reference, 160);
            if (holds.Values.Any(h => string.Equals(h.Agreement.Reference, reference, StringComparison.OrdinalIgnoreCase)))
                throw Conflict();
            return new ContractRetention(id, Available(hold.Amount), hold.From, hold.Until, new(actor, now, reference));
        }
        if (action.Guarantee is { } deed)
        {
            if (deed.From == default || deed.Until < deed.From) throw Invalid();
            return new ContractGuarantee(id, Positive(deed.Amount), deed.From, deed.Until, actor, now);
        }
        if (action.Receipt is { } receipt)
            return new ContractPayment(Available(receipt.Amount), receipt.On,
                new(actor, now, Payment(receipt.Reference, receipt.On, today)));
        if (action.Release is { } release)
        {
            var item = Hold(release.HoldId);
            if (item.Release != null) throw Conflict();
            if (item.Agreement.ActorId == actor) throw Forbidden();
            if (release.GuaranteeId is Guid guaranteeId)
            {
                if (!canReadDeeds) throw Forbidden();
                var guarantee = Guarantee(guaranteeId);
                if (guarantee.RecordedBy == actor) throw Forbidden();
                if (!RetentionRules.Covers(guarantee, item, today)) throw Conflict();
            }
            else if (item.Until > today) throw Conflict();
            return new ReleasedRetention(item.Id, release.GuaranteeId, Text(release.Reference, 160));
        }
        if (action.Payout is { } payout)
        {
            var item = Hold(payout.HoldId);
            if (item.Release == null || item.Payout != null) throw Conflict();
            if (item.Release.ActorId == actor) throw Forbidden();
            if (payout.On < DateOnly.FromDateTime(item.Release.RecordedAt)) throw Invalid();
            return new DatedPayout(item.Id, payout.On, Payment(payout.Reference, payout.On, today));
        }
        if (action.Return is not { } giveBack) throw Invalid();
        var active = Guarantee(giveBack.GuaranteeId);
        if (!canReadDeeds || active.RecordedBy == actor) throw Forbidden();
        if (active.Returned != null || active.HoldId is Guid linked &&
            (Hold(linked).Until > today || Hold(linked).Payout == null)) throw Conflict();
        return new ReturnedGuarantee(active.Id, Text(giveBack.Reference, 160));
    }
}
