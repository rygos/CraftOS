using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;

namespace CraftOS.TimeTracking;

internal sealed record WarningEvidence(string Reference, string Document)
{
    // Stable V1 representation. Do not serialize DTOs, display strings, floating-point
    // durations, or runtime hash codes. A reference is an identifier, never access authority.
    internal static WarningEvidence From(WarningBasis basis)
    {
        var warning = basis.Warning;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Format = 1, Kind = warning.Kind.ToString(), StartTicks = warning.StartUtc.UtcTicks,
            EndTicks = warning.EndUtc.UtcTicks, ActualTicks = warning.Actual.Ticks, LimitTicks = warning.Limit.Ticks,
            Current = Shift(basis.Current), Previous = basis.Previous is { } previous ? Shift(previous) : null,
            Models = basis.Models.Select(m => new { m.AssignmentId, m.AssignmentRevision, m.ModelId, m.ModelRevision })
        });
        return new(Convert.ToHexString(SHA256.HashData(bytes)), Encoding.UTF8.GetString(bytes));
    }

    private static object Shift(WarningShift shift) => new
    {
        shift.Key.TenantId, shift.Key.CompanyId, shift.Key.EmployeeId,
        TimesheetId = shift.Key.Id, shift.Version, shift.CorrectionId
    };

    // A different reviewer, membership, company, branch or date requires a fresh selection.
    // This routing reference is deliberately separate from the actual warning's identity.
    internal static string Subject(ModuleActor actor, Guid reviewer, Guid company, DateOnly day,
        WarningEmployee employee, Guid user) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            actor.TenantId, company, day, actor.UserId, actor.MembershipId, reviewer,
            employee.BranchId, employee.EmployeeId, SubjectMembership = employee.MembershipId, user
        })));
}
