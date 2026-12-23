using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Infrastructure.Migrations;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class MobileAttendanceBindingTests
{
    // Focused model metadata test. Actual PostgreSQL migration, RLS,
    // deferred commit and HTTP behavior are covered by separate integration checks.
    private static ModelBuilder BuildDraftModel()
    {
        var builder = new ModelBuilder();
        builder.HasDefaultSchema("time_tracking");
        var sheet = builder.Entity<Timesheet>();
        sheet.Ignore(s => s.Entries);
        sheet.HasKey(s => new { s.TenantId, s.CompanyId, s.EmployeeId, s.Id });
        sheet.Property(s => s.RequestId).IsRequired(false);
        MobileAttendanceModel.Configure(builder);
        return builder;
    }

    [Fact]
    public void ConflictReservationHasOnlyFourScopedIdsAndGeneratedConflictBinding()
    {
        var model = BuildDraftModel().Model;
        var claim = model.FindEntityType(typeof(MobileAttendanceConflictClaim))!;
        Assert.Equal(new[] { "CompanyId", "EmployeeId", "OperationId", "TenantId" }, claim.GetProperties().Select(p => p.Name).Order());
        Assert.Equal(new[] { "TenantId", "CompanyId", "EmployeeId", "OperationId" }, claim.FindPrimaryKey()!.Properties.Select(p => p.Name));
        var receipt = model.FindEntityType(typeof(MobileAttendanceReceipt))!;
        var generated = receipt.FindProperty(nameof(MobileAttendanceReceipt.ConflictOperationId))!;
        Assert.True(generated.IsNullable);
        Assert.Equal("CASE WHEN timesheet_id IS NULL THEN operation_id ELSE NULL END", generated.GetComputedColumnSql());
        var toClaim = Assert.Single(receipt.GetForeignKeys(), fk => fk.PrincipalEntityType == claim);
        Assert.Equal(new[] { "TenantId", "CompanyId", "EmployeeId", "ConflictOperationId" }, toClaim.Properties.Select(p => p.Name));
        var conflictKey = Assert.Single(receipt.GetIndexes(), index => index.GetDatabaseName() == "uq_mobile_attendance_conflict_operation");
        Assert.True(conflictKey.IsUnique);
        Assert.Null(conflictKey.GetFilter());
    }

    [Fact]
    public void PositiveBindingUsesScopedRequestAndKeepsHistoricalRequestNullable()
    {
        var model = BuildDraftModel().Model;
        var sheet = model.FindEntityType(typeof(Timesheet))!;
        Assert.True(sheet.FindProperty(nameof(Timesheet.RequestId))!.IsNullable);
        Assert.DoesNotContain(sheet.GetKeys(), key => key.Properties.Any(p => p.Name == "RequestId"));
        var requestKey = Assert.Single(sheet.GetIndexes(), index => index.GetDatabaseName() == "uq_mobile_attendance_timesheet_request");
        Assert.Equal(new[] { "TenantId", "CompanyId", "EmployeeId", "Id", "RequestId" }, requestKey.Properties.Select(p => p.Name));
        Assert.True(requestKey.IsUnique);
        Assert.Null(requestKey.GetFilter());
        Assert.Contains("FOREIGN KEY (tenant_id, company_id, employee_id, timesheet_id, operation_id)", MobileAttendanceReceipts.BindingConstraintsSql);
        Assert.Contains("REFERENCES time_tracking.timesheet (tenant_id, company_id, employee_id, id, request_id)", MobileAttendanceReceipts.BindingConstraintsSql);
        Assert.Contains("REFERENCES time_tracking.mobile_attendance_receipt (tenant_id, company_id, employee_id, conflict_operation_id)", MobileAttendanceReceipts.BindingConstraintsSql);
        Assert.Contains("DEFERRABLE INITIALLY DEFERRED", MobileAttendanceReceipts.BindingConstraintsSql);
    }
}
