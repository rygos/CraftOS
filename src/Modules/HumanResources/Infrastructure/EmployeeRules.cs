using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.HumanResources;

internal static class EmployeeRules
{
    internal static string Number(string? input)
    {
        var number = Text(input, 32).ToUpperInvariant();
        if (!char.IsAsciiLetterOrDigit(number[0]) ||
            number.Any(c => !char.IsAsciiLetterOrDigit(c) && !"._/-".Contains(c))) throw Invalid();
        return number;
    }

    internal static string Text(string? input, int limit)
    {
        var text = input?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > limit || input!.Any(char.IsControl)) throw Invalid();
        return text;
    }

    internal static EmployeeDetails Validate(EmployeeDetails? input, Workplace options, Guid? previous,
        bool mayLink)
    {
        if (input?.Active is null || input.BranchId is Guid branch && !options.Branches.Any(b => b.Id == branch))
            throw Invalid();
        if (input.TeamId is Guid team && !options.Teams.Any(t => t.Id == team &&
            (t.BranchId is null || t.BranchId == input.BranchId))) throw Invalid();
        if (input.ChangeAccount && !mayLink) throw Forbidden();
        if (!input.ChangeAccount && input.MembershipId.HasValue) throw Invalid();
        var binding = input.ChangeAccount ? input.MembershipId : previous;
        if (input.ChangeAccount && binding is Guid member && !options.Accounts.Any(a => a.MembershipId == member))
            throw Invalid();
        return input with { Name = Text(input.Name, 120), Job = Text(input.Job, 90), MembershipId = binding };
    }
}
