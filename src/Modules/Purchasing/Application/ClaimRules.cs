using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing;

public static class ClaimRules
{
    public static string Status(bool dispatched, string? last) => last switch
    {
        "cancel" => "cancelled",
        "credit" => "review",
        "approve" => "approved",
        "decline" => "declined",
        _ => dispatched ? "returned" : "open"
    };

    public static ChangeClaim Normalize(ChangeClaim input)
    {
        if (input.RequestId == Guid.Empty || input.Revision < 0 ||
            input.Action is not ("cancel" or "credit" or "approve" or "decline")) throw Invalid();
        if (input.Action != "credit" && (input.Reference != null || input.Net != null)) throw Invalid();
        return input with
        {
            Reason = Text(input.Reason, 300),
            Reference = input.Action == "credit" ? Number(input.Reference) : null,
            Net = input.Action == "credit" ? PurchaseRules.Money(input.Net) : null
        };
    }

    public static void CheckChange(string status, string action, bool sameAuthor)
    {
        var allowed = action switch
        {
            "cancel" => status == "open",
            "credit" => status is "returned" or "declined",
            "approve" or "decline" => status == "review",
            _ => false
        };
        if (!allowed) throw Conflict();
        if (action is "approve" or "decline" && sameAuthor) throw Forbidden();
    }
}
