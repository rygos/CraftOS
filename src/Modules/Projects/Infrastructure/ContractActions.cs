using System.Text.Json;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public sealed partial class OrderRegister
{
    private static object PlanContract(ContractAction data, ContractHistory book, OrderEntry order, OrderTerms? terms,
        string company, ContractAccess access, Guid actor, Guid id, DateTime now)
    {
        if (data.Base is { } initial)
        {
            if (book.Current != null || order.FromQuote != (terms != null)) throw Stale();
            if (!initial.Confirmed || terms != null && initial.Lines != null) throw BadPlan();
            var lines = terms == null ? initial.Lines : terms.Items.Select(i =>
                new ContractPosition(i.Name, i.Quantity, i.Unit, i.Net)).ToArray();
            var work = ContractRules.Work(lines, initial.Delivery, terms?.Currency ?? "EUR");
            if (terms != null && (terms.Net != work.Net || terms.CustomerId != order.CustomerId ||
                terms.CompanyId != order.CompanyId)) throw ContractRules.Corrupt();
            return new ContractVersion(id, 1, null, Label(initial.Reference, 160), work, now, actor, null);
        }

        var current = book.Current ?? throw Stale();
        var open = book.Open;
        if (data.Withdraw is { } stop)
        {
            if (open == null || open.Sheet.Id != stop.ChangeId) throw Stale();
            if (open.Status == "pending" ? !access.Send : !access.Edit) throw Denied();
            return new CanceledChange(stop.ChangeId, Label(stop.Reason, 500));
        }
        if (open?.Status == "pending") throw Stale();
        if (data.Send is { } send)
        {
            if (!send.Confirmed) throw BadPlan();
            if (open?.Status != "draft" || open.Sheet.Id != send.ChangeId || open.Digest != send.Digest ||
                open.BaseId != current.Id || ContractRules.Number(open.Sheet.Proposed.Net) < book.Ledger.Committed)
                throw Stale();
            if (send.UserId == actor || send.UserId == open.PreparedBy) throw Denied();
            return new PostedChange(open.Sheet, open.Digest);
        }
        if (data.Draft is { } proposal)
        {
            if (open != null) throw Stale();
            var sheet = ContractRules.Compare(id, book.Changes.Count + 1, order, company, current, proposal,
                book.Ledger.Committed);
            return new ChangeRecord(sheet, current.Id, ContractRules.Digest(sheet), actor, now, "draft");
        }
        return book.Ledger.Plan(data, current.Work.Net, id, actor, now, access.Deeds);
    }

    private static OrderDeed Certificate(ContractEntry row, ContractGuarantee entry, GuaranteeInput input,
        string currency)
    {
        var issuer = Label(input.Issuer, 160);
        var certificate = Label(input.Certificate, 160);
        var key = Fingerprint(issuer.ToUpperInvariant() + "\n" + certificate.ToUpperInvariant());
        if (string.IsNullOrWhiteSpace(input.Wording) || input.Wording.Length > 16000 ||
            input.Wording.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) throw BadPlan();
        var content = JsonSerializer.Serialize(new GuaranteeDeed(entry.Id, certificate, issuer,
            Label(input.Custody, 320), input.Wording, entry.Amount, currency, entry.From, entry.Until,
            string.Empty, row.ActorId, row.OccurredAt));
        return new(row.TenantId, row.OrderId, row.CompanyId, row.CustomerId, entry.Id, row.ActorId,
            key, content, Fingerprint(content));
    }
}
