using System.Collections.Immutable;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;

namespace CraftOS.Inventory;

// Trusted, current assignment context supplied by a future host adapter.
// No lookup in this core and no authority conveyed by an ID from a scan.
public readonly record struct MaterialWorkScope(Guid TenantId, Guid CompanyId, Guid BranchId, Guid UserId,
    Guid MembershipId, Guid EmployeeId, Guid AppointmentId, Guid AssignmentId, Guid ProjectId,
    Guid TaskId, Guid PackageId, Guid SiteId, MovementOrder Order, Guid? TeamId)
{
    internal bool Valid => TenantId != Guid.Empty && CompanyId != Guid.Empty && BranchId != Guid.Empty &&
        UserId != Guid.Empty && MembershipId != Guid.Empty && EmployeeId != Guid.Empty &&
        AppointmentId != Guid.Empty && AssignmentId != Guid.Empty && ProjectId != Guid.Empty &&
        TaskId != Guid.Empty && PackageId != Guid.Empty && SiteId != Guid.Empty &&
        Order is { } order && order.CustomerId != Guid.Empty && order.OrderId != Guid.Empty &&
        TeamId != Guid.Empty;
}

public readonly record struct MaterialAssignment(MaterialWorkScope Scope, long EmployeeRevision,
    long AssignmentRevision, long AllocationRevision, long ProjectRevision)
{
    internal bool Valid => Scope.Valid && EmployeeRevision > 0 && AssignmentRevision > 0 &&
        AllocationRevision > 0 && ProjectRevision > 0;
}

// A deterministic snapshot, not an inventory reservation. Free quantities
// are included because a reservation may change without advancing stock sequence.
public readonly record struct MaterialPin(MaterialAssignment Assignment, Guid WarehouseId, Guid WarehouseBranchId,
    Guid PlaceId, Guid AccountId, Guid ProductId, Guid VariantId, Guid LabelId,
    long CatalogRevision, long StockSequence, long TrackingRevision, long PolicyRevision,
    long WarehouseGrantRevision, string Unit, bool NeedsSerial, bool NeedsBatch, string? Serial, string? Batch,
    decimal AccountAvailable, decimal LabelFree)
{
    internal decimal Free => Math.Min(AccountAvailable, LabelFree);
}

// The future adapter must resolve all matching identifiers before filtering,
// check active variant, exact scope and warehouse rights under the real locks,
// and supply the actual place/tag free quantity (not a company-wide total).
public sealed record MaterialMatch(MaterialPin Pin, MarkView Label, TrackingInfo? Tracking,
    bool Active, bool MayRead, bool MayConsume, bool MayReportShortage);
public sealed record MaterialScanAccess(MaterialAssignment Assignment, Scan ForScan, bool Assigned,
    bool MayRead, ImmutableArray<MaterialMatch> Matches);

public enum MaterialIntentKind { Consume = 1, ReportShortage }
public enum MaterialIntentStatus { Invalid, Unavailable, Conflict, Shortage, Ready, Pending }
public sealed record MaterialResolution(MaterialIntentStatus Status, MaterialPin? Pin = null);
public sealed record MaterialIntentRequest(Guid RequestId, MaterialIntentKind Kind,
    Scan Scan, MaterialPin Expected, string Quantity, string Unit, string Reason);

// A prepared, still-open local intention. Never a stock movement, supplier
// order, server acknowledgement or permission to write.
public sealed record MaterialIntent(MaterialIntentRequest Request, decimal Required, decimal Missing);
public sealed record MaterialIntentResult(MaterialIntentStatus Status, MobileMaterialIntents? Intents = null,
    MaterialIntent? Intent = null, decimal? Missing = null);

public sealed class MobileMaterialIntents
{
    public MaterialWorkScope Scope { get; }
    public ImmutableArray<MaterialIntent> History { get; }

    public MobileMaterialIntents(MaterialWorkScope scope)
    {
        if (!scope.Valid) throw new ArgumentException("Ungültiger Auftragskontext.", nameof(scope));
        Scope = scope;
        History = [];
    }

    private MobileMaterialIntents(MobileMaterialIntents prior, MaterialIntent intent)
    {
        Scope = prior.Scope;
        History = prior.History.Add(intent);
    }

    public MaterialResolution Resolve(Scan scan, MaterialScanAccess? current)
    {
        if (!ValidScan(scan)) return new(MaterialIntentStatus.Invalid);
        var match = Current(scan, current);
        return match is null ? new(MaterialIntentStatus.Unavailable) :
            new(MaterialIntentStatus.Ready, match.Pin);
    }

    public MaterialIntentResult Prepare(MaterialIntentRequest request, MaterialScanAccess? current)
    {
        if (request is null || request.RequestId == Guid.Empty || !Enum.IsDefined(request.Kind) ||
            !ValidScan(request.Scan)) return new(MaterialIntentStatus.Invalid);
        if (request.Expected.Assignment.Scope != Scope) return new(MaterialIntentStatus.Unavailable);
        var match = Current(request.Scan, current);
        if (match is null) return new(MaterialIntentStatus.Unavailable);

        // Separate prospective action permissions. A read or a planned
        // shortage is not an Inventory post or a Purchasing order right.
        if (request.Kind == MaterialIntentKind.Consume ? !match.MayConsume : !match.MayReportShortage)
            return new(MaterialIntentStatus.Unavailable);
        if (match.Pin != request.Expected) return new(MaterialIntentStatus.Conflict);

        decimal required;
        MaterialIntentRequest canonical;
        try
        {
            if (request.Unit != match.Pin.Unit) return new(MaterialIntentStatus.Invalid);
            required = MovementRules.Quantity(request.Quantity);
            MovementRules.CheckLabels(match.Tracking, match.Pin.Serial, match.Pin.Batch, required);
            canonical = request with { Quantity = StockRules.Format(required), Reason = StockRules.Text(request.Reason) };
        }
        catch (ModuleException) { return new(MaterialIntentStatus.Invalid); }

        // Exact immutable retry only after rechecking current scope, action
        // permissions, label and stock state. Old pending entries never become
        // a second entry or a successful server receipt.
        var prior = History.SingleOrDefault(i => i.Request.RequestId == request.RequestId);
        if (prior is not null)
            return prior.Request == canonical
                ? new(MaterialIntentStatus.Pending, this, prior, prior.Missing)
                : new(MaterialIntentStatus.Conflict);
        var missing = Math.Max(0m, required - match.Pin.Free);
        if (request.Kind == MaterialIntentKind.Consume && missing > 0)
            return new(MaterialIntentStatus.Shortage, Missing: missing);
        if (request.Kind == MaterialIntentKind.ReportShortage && missing == 0)
            return new(MaterialIntentStatus.Conflict);
        var pending = new MaterialIntent(canonical, required, missing);
        return new(MaterialIntentStatus.Pending, new(this, pending), pending, missing);
    }

    private MaterialMatch? Current(Scan scan, MaterialScanAccess? current)
    {
        // Count before filtering: never select an authorized-looking match
        // from an ambiguous result or infer an order from a barcode.
        if (current is not { Assigned: true, MayRead: true } || current.ForScan != scan ||
            !current.Assignment.Valid || current.Assignment.Scope != Scope ||
            current.Matches.IsDefault || current.Matches.Length != 1) return null;
        var match = current.Matches[0];
        if (match is not { Active: true, MayRead: true } || match.Pin.Assignment != current.Assignment ||
            !ValidPin(match, scan)) return null;
        return match;
    }

    // Mirrors the existing CatalogRules.Payload (ordinal printable ASCII,
    // case-sensitive, no trimming, 96 barcode/200 QR). Never interpret a QR URL.
    private static bool ValidScan(Scan? scan) => scan is { Code: { Length: > 0 } code } &&
        (scan.Kind == "barcode" && code.Length <= 96 || scan.Kind == "qr" && code.Length <= 200) &&
        code.All(c => c is >= '!' and <= '~');

    private static bool ValidPin(MaterialMatch match, Scan scan)
    {
        var p = match.Pin;
        if (!p.Assignment.Valid || p.WarehouseId == Guid.Empty || p.WarehouseBranchId != p.Assignment.Scope.BranchId ||
            p.PlaceId == Guid.Empty || p.AccountId == Guid.Empty || p.ProductId == Guid.Empty ||
            p.VariantId == Guid.Empty || p.LabelId == Guid.Empty || p.CatalogRevision <= 0 ||
            p.StockSequence < 0 || p.TrackingRevision < 0 || p.PolicyRevision <= 0 || p.WarehouseGrantRevision < 0 ||
            match.Label is not { } label || label.Id != p.LabelId || label.VariantId != p.VariantId ||
            (scan.Kind == "barcode" ? label.Barcode : label.Qr) != scan.Code ||
            !ValidAmount(p.AccountAvailable) || !ValidAmount(p.LabelFree) ||
            (match.Tracking?.Revision ?? 0) != p.TrackingRevision ||
            (match.Tracking?.Serial == true) != p.NeedsSerial || (match.Tracking?.Batch == true) != p.NeedsBatch ||
            match.Tracking is { Revision: <= 0 }) return false;
        try
        {
            if (StockRules.Unit(p.Unit) != p.Unit ||
                p.Serial != (p.NeedsSerial ? MovementRules.Label(label.Serial) : null) ||
                p.Batch != (p.NeedsBatch ? MovementRules.Label(label.Batch) : null)) return false;
            MovementRules.CheckLabels(match.Tracking, p.Serial, p.Batch, 1m);
            return true;
        }
        catch (ModuleException) { return false; }
    }

    private static bool ValidAmount(decimal amount) => amount >= 0 && amount <= StockRules.Maximum &&
        decimal.Round(amount, 6) == amount;
}
