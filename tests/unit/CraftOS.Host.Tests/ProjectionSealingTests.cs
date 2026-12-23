using CraftOS.Context;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class ProjectionSealingTests
{
    private readonly PeriodSubmission submission = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UnixEpoch, "2025-01", 100, 200,
        1, null, "preview", new string('B', 64), "{}");

    private PeriodDelivery Delivery(PeriodRecipient recipient)
    {
        var p = submission;
        return new(p.TenantId, p.CompanyId, p.Id, recipient, p.BranchId, p.EmployeeId, p.ActorId,
            p.MembershipId, p.Month, p.Version, p.PreviousId, p.SourceKey);
    }

    [Fact]
    public void VerificationToleratesJsonbOrderingButNoAdditionalOrChangedData()
    {
        var d = Delivery(PeriodRecipient.Payroll);
        var row = PeriodProjectionWriter.Seal(submission, d.PeriodId, d.Recipient, new PeriodDurations("1", "2", "3", "4"));
        var reordered = row with { Payload = """{ "Break":"3", "Gaps":"4", "Travel":"2", "Work":"1" }""" };
        var pay = PeriodProjectionWriter.Payroll(d, reordered);
        Assert.Equal((d.EmployeeId, 1L, 2L, 3L, 4L), (pay.EmployeeId, pay.Work, pay.Travel, pay.Break, pay.Gaps));
        foreach (var invalid in new[]
        {
            row with { Payload = row.Payload.Replace("1", "9", StringComparison.Ordinal) },
            row with { Payload = row.Payload[..^1] + ",\"Reason\":\"private\"}" },
            row with { PayloadKey = new string('A', 64) }, row with { ContractVersion = 2 },
            row with { SeriesId = Guid.NewGuid() }, row with { TenantId = Guid.NewGuid() },
            row with { CompanyId = Guid.NewGuid() }, row with { SourceKey = new string('A', 64) },
            row with { PeriodId = Guid.NewGuid() }, row with { Recipient = PeriodRecipient.Projects }
        }) Assert.Throws<ModuleException>(() => PeriodProjectionWriter.Payroll(d, invalid));
        Assert.Throws<ModuleException>(() => PeriodProjectionWriter.Projects(Delivery(PeriodRecipient.Projects), row));
    }

    [Fact]
    public void BothTargetsRejectAReboundApprovalEvenIfTheProjectionIsUnchanged()
    {
        var p = submission with { Version = 3, PreviousId = Guid.NewGuid() };
        var first = p.PreviousId!.Value;
        var payroll = PeriodProjectionWriter.Seal(p, first, PeriodRecipient.Payroll, new PeriodDurations("1", "2", "3", "4"));
        var projects = PeriodProjectionWriter.Seal(p, first, PeriodRecipient.Projects, Array.Empty<ReleasedAllocation>());
        var d = Delivery(PeriodRecipient.Payroll) with { Version = p.Version, PreviousId = p.PreviousId };
        Assert.Equal(p.EmployeeId, PeriodProjectionWriter.Payroll(d, payroll).EmployeeId);
        Assert.Empty(PeriodProjectionWriter.Projects(d with { Recipient = PeriodRecipient.Projects }, projects).Lines);
        foreach (var changed in new[]
        {
            d with { BranchId = Guid.NewGuid() }, d with { EmployeeId = Guid.NewGuid() },
            d with { ApplicantId = Guid.NewGuid() }, d with { ApplicantMembershipId = Guid.NewGuid() },
            d with { Month = "2025-02" }, d with { Version = 4 }, d with { PreviousId = Guid.NewGuid() }
        })
        {
            Assert.Throws<ModuleException>(() => PeriodProjectionWriter.Payroll(changed, payroll));
            Assert.Throws<ModuleException>(() =>
                PeriodProjectionWriter.Projects(changed with { Recipient = PeriodRecipient.Projects }, projects));
        }
    }

    [Fact]
    public void AllocationUsesOnlyTheBoundAssignmentAndItsPreciseMonthIntersection()
    {
        var sheet = Guid.NewGuid();
        var span = new PeriodAllocation(Guid.NewGuid(), 199, 200);
        var bound = new PeriodProjectionWriter.Bounds(span.Id, sheet, 199, 211, Guid.NewGuid(), 7, Guid.NewGuid(),
            Guid.NewGuid(), true);
        var line = PeriodProjectionWriter.ProjectLine(submission, sheet, span, bound);
        Assert.Equal(new(span.Id, bound.ProjectId, 7, bound.OrderId, bound.TaskId, true, 1), line);
        foreach (var invalid in new[] { bound with { Start = 198 }, bound with { End = 199 },
            bound with { OrderId = Guid.Empty }, bound with { Id = Guid.NewGuid() }, bound with { Sheet = Guid.NewGuid() } })
            Assert.Throws<ModuleException>(() => PeriodProjectionWriter.ProjectLine(submission, sheet, span, invalid));

        var d = Delivery(PeriodRecipient.Projects);
        var row = PeriodProjectionWriter.Seal(submission, d.PeriodId, d.Recipient, new[] { line });
        Assert.Equal(line, Assert.Single(PeriodProjectionWriter.Projects(d, row).Lines));
        var wrong = row with { Payload = row.Payload.Replace("true", "false", StringComparison.Ordinal) };
        Assert.Throws<ModuleException>(() => PeriodProjectionWriter.Projects(d, wrong));
    }
}
