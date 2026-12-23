using CraftOS.Catalog.Contracts.V1;
using CraftOS.Inventory;
using CraftOS.Inventory.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class MobileMaterialTests
{
    private static Guid Id(int n) => Guid.Parse($"00000000-0000-4000-8000-{n:x12}");
    private static readonly MaterialWorkScope Scope = new(Id(1), Id(2), Id(3), Id(4), Id(5), Id(6), Id(7),
        Id(8), Id(9), Id(10), Id(11), Id(12), new(Id(13), Id(14)), null);
    private static readonly MaterialAssignment Assignment = new(Scope, 7, 8, 9, 10);
    private static readonly MaterialPin Pin = new(Assignment, Id(15), Scope.BranchId, Id(16), Id(17), Id(18), Id(19),
        Id(20), 11, 12, 0, 3, 2, "M", false, false, null, null, 5m, 3m);
    private static readonly MarkView Label = new(Pin.LabelId, Pin.VariantId, "0002345678901",
        "https://synthetic.invalid/opaque?part=123", null, null);
    private static readonly Scan Barcode = new("barcode", Label.Barcode);
    private static readonly Scan Qr = new("qr", Label.Qr);
    private static readonly MaterialMatch Match = new(Pin, Label, null, true, true, true, true);

    private static MaterialScanAccess Access(Scan? scan = null, MaterialMatch? match = null) =>
        new((match ?? Match).Pin.Assignment, scan ?? Barcode, true, true, [match ?? Match]);

    private static MaterialIntentRequest Request(string quantity = "2.125", MaterialIntentKind kind = MaterialIntentKind.Consume,
        Guid? id = null, MaterialPin? pin = null, Scan? scan = null) =>
        new(id ?? Id(21), kind, scan ?? Barcode, pin ?? Pin, quantity, (pin ?? Pin).Unit, "Synthetische Prüfung");

    private static void Rejected(MobileMaterialIntents intents, MaterialIntentRequest request,
        MaterialScanAccess? access, MaterialIntentStatus expected, decimal? missing = null)
    {
        var result = intents.Prepare(request, access);
        Assert.Equal(expected, result.Status);
        Assert.Null(result.Intent);
        Assert.Null(result.Intents);
        Assert.Equal(missing, result.Missing);
    }

    private static MobileMaterialIntents Pending(MaterialIntentResult result, decimal required, decimal missing)
    {
        Assert.Equal(MaterialIntentStatus.Pending, result.Status);
        Assert.Equal(missing, result.Missing);
        var intent = Assert.IsType<MaterialIntent>(result.Intent);
        Assert.Equal(required, intent.Required);
        Assert.Equal(missing, intent.Missing);
        return Assert.IsType<MobileMaterialIntents>(result.Intents);
    }

    [Fact]
    public void BarcodeAndQrResolveTheSameExactAuthorizedPlaceWithoutActingOnUrl()
    {
        var intents = new MobileMaterialIntents(Scope);
        foreach (var scan in new[] { Barcode, Qr })
        {
            var resolved = intents.Resolve(scan, Access(scan));
            Assert.Equal(MaterialIntentStatus.Ready, resolved.Status);
            Assert.Equal(Pin, resolved.Pin);
        }
        Assert.Equal(MaterialIntentStatus.Unavailable, intents.Resolve(Qr, Access(Barcode)).Status);
        foreach (var scan in new[] { new Scan("qr", Label.Qr.ToUpperInvariant()), new("barcode", "unknown") })
            Assert.Equal(MaterialIntentStatus.Unavailable, intents.Resolve(scan, Access(scan)).Status);
        foreach (var scan in new[]
        {
            new Scan("url", Label.Qr), new Scan("qr", " "), new Scan("barcode", Label.Barcode + " "),
            new Scan("barcode", new string('1', 97)), new Scan("qr", new string('X', 201)),
            new Scan("qr", "abc\n123"), new Scan("barcode", "１２３"), new Scan(null, Label.Barcode)
        })
            Assert.Equal(MaterialIntentStatus.Invalid, intents.Resolve(scan, Access(scan)).Status);
        Assert.Empty(intents.History);
    }

    [Fact]
    public void UnknownAmbiguousForeignRetiredAndDeniedCandidatesReturnNoReference()
    {
        var intents = new MobileMaterialIntents(Scope);
        var foreign = Match with { Pin = Pin with { Assignment = Assignment with { Scope = Scope with { BranchId = Id(99) } } } };
        foreach (var access in new MaterialScanAccess?[]
        {
            null, Access() with { Matches = [] }, Access() with { Matches = [Match, Match] },
            Access() with { Matches = [Match, foreign] }, Access(match: foreign),
            Access() with { Assigned = false }, Access() with { MayRead = false },
            Access(match: Match with { Active = false }), Access(match: Match with { MayRead = false }),
            Access(match: Match with { Pin = Pin with { WarehouseBranchId = Id(99) } }),
            Access(match: Match with { Label = Label with { VariantId = Id(99) } }),
            Access(match: Match with { Label = Label with { Id = Id(99) } }),
            Access(match: Match with { Pin = Pin with { PlaceId = Guid.Empty } })
        })
        {
            var result = intents.Resolve(Barcode, access);
            Assert.Equal(MaterialIntentStatus.Unavailable, result.Status);
            Assert.Null(result.Pin);
            Rejected(intents, Request(), access, MaterialIntentStatus.Unavailable);
        }
        foreach (var scope in new[]
        {
            Scope with { TenantId = Id(99) }, Scope with { CompanyId = Id(99) },
            Scope with { UserId = Id(99) }, Scope with { MembershipId = Id(99) }, Scope with { EmployeeId = Id(99) },
            Scope with { BranchId = Id(99) }, Scope with { AssignmentId = Id(99) }, Scope with { AppointmentId = Id(99) },
            Scope with { ProjectId = Id(99) }, Scope with { TaskId = Id(99) }, Scope with { PackageId = Id(99) },
            Scope with { SiteId = Id(99) }, Scope with { Order = new(Id(99), Scope.Order.OrderId) },
            Scope with { Order = new(Scope.Order.CustomerId, Id(99)) }, Scope with { TeamId = Id(99) }
        })
        {
            var source = Match with { Pin = Pin with { Assignment = Assignment with { Scope = scope } } };
            Rejected(intents, Request(), Access(match: source), MaterialIntentStatus.Unavailable);
        }
        Assert.Empty(intents.History);
    }

    [Fact]
    public void ExplicitConsumptionIsAnImmutablePendingCandidateAndExactRetryDoesNotDuplicate()
    {
        var empty = new MobileMaterialIntents(Scope);
        var request = Request("02.125000") with { Reason = " Synthetische Prüfung " };
        var first = Pending(empty.Prepare(request, Access()), 2.125m, 0m);
        var original = Assert.Single(first.History);
        Assert.Equal("2.125", original.Request.Quantity);
        Assert.Equal("Synthetische Prüfung", original.Request.Reason);
        Assert.Equal(Pin, original.Request.Expected);
        Assert.Empty(empty.History);
        var repeat = first.Prepare(Request("2.125"), Access());
        Assert.Same(first, Pending(repeat, 2.125m, 0m));
        Assert.Same(original, repeat.Intent);
        Rejected(first, Request("2"), Access(), MaterialIntentStatus.Conflict);
        Rejected(first, Request("2.125", scan: Qr), Access(Qr), MaterialIntentStatus.Conflict);
        Rejected(first, Request() with { Reason = "changed" }, Access(), MaterialIntentStatus.Conflict);

        // These are intentions, not reservations. A separate ID does not alter
        // the pinned stock or falsely report that either operation was booked.
        var second = Pending(first.Prepare(Request("2.125", id: Id(22)), Access()), 2.125m, 0m);
        Assert.Equal(2, second.History.Length);
        Assert.Single(first.History);
        Assert.Equal(original, second.History[0]);
        Assert.Equal(Pin, second.History[1].Request.Expected);
        Assert.Equal(5m, Pin.AccountAvailable);
        Assert.Equal(3m, Pin.LabelFree);
    }

    [Fact]
    public void ShortageNeverPartiallyConsumesOrAutomaticallyOrders()
    {
        var empty = new MobileMaterialIntents(Scope);
        Rejected(empty, Request("4"), Access(), MaterialIntentStatus.Shortage, 1m);
        Rejected(empty, Request("4", MaterialIntentKind.ReportShortage),
            Access(match: Match with { MayReportShortage = false }), MaterialIntentStatus.Unavailable);
        Rejected(empty, Request("2", MaterialIntentKind.ReportShortage), Access(), MaterialIntentStatus.Conflict);
        Rejected(empty, Request("4"), Access(match: Match with { MayConsume = false }), MaterialIntentStatus.Unavailable);
        var shortage = Pending(empty.Prepare(Request("4", MaterialIntentKind.ReportShortage),
            Access(match: Match with { MayConsume = false })), 4m, 1m);
        var original = Assert.Single(shortage.History);
        Assert.Equal(MaterialIntentKind.ReportShortage, original.Request.Kind);
        Assert.Equal(1m, original.Missing);
        Assert.Same(shortage, Pending(shortage.Prepare(Request("4.000", MaterialIntentKind.ReportShortage), Access()), 4m, 1m));
        Rejected(shortage, Request("4") with { Expected = Pin with { LabelFree = 5m } },
            Access(match: Match with { Pin = Pin with { LabelFree = 5m } }), MaterialIntentStatus.Conflict);
        Assert.Empty(empty.History);
        Assert.Single(shortage.History);
    }

    [Fact]
    public void EveryCurrentRevisionAndFreeQuantityMustAgreeEvenWithoutSequenceChange()
    {
        var empty = new MobileMaterialIntents(Scope);
        var pending = Pending(empty.Prepare(Request(), Access()), 2.125m, 0m);
        foreach (var target in new[]
        {
            Pin with { Assignment = Assignment with { EmployeeRevision = 8 } },
            Pin with { Assignment = Assignment with { AssignmentRevision = 9 } },
            Pin with { Assignment = Assignment with { AllocationRevision = 10 } },
            Pin with { Assignment = Assignment with { ProjectRevision = 11 } },
            Pin with { CatalogRevision = 12 }, Pin with { StockSequence = 13 }, Pin with { PolicyRevision = 4 },
            Pin with { WarehouseGrantRevision = 3 }, Pin with { AccountAvailable = 4m }, Pin with { LabelFree = 2m },
            Pin with { AccountId = Id(99) }, Pin with { PlaceId = Id(99) }, Pin with { WarehouseId = Id(99) },
            Pin with { Unit = "ST" }, Pin with { LabelId = Id(99) }
        })
        {
            var fresh = Match with { Pin = target, Label = Label with { Id = target.LabelId } };
            var access = Access(match: fresh);
            Assert.Equal(MaterialIntentStatus.Ready, empty.Resolve(Barcode, access).Status);
            Rejected(empty, Request(), access, MaterialIntentStatus.Conflict);
            Rejected(pending, Request(), access, MaterialIntentStatus.Conflict);
        }
        var rule = new TrackingInfo(1, false, false, "synthetic", Id(4), DateTime.UnixEpoch);
        var changedTracking = Access(match: Match with { Pin = Pin with { TrackingRevision = 1 }, Tracking = rule });
        Rejected(pending, Request(), changedTracking, MaterialIntentStatus.Conflict);
        Assert.Single(pending.History);
    }

    [Fact]
    public void QuantityAndTrackingRulesAreExactWithoutConversionsOrSerialSubstitution()
    {
        var empty = new MobileMaterialIntents(Scope);
        foreach (var value in new[] { "", "0", "-1", "1,5", "1e2", ".1", "1.", "1.0000001", "1000000000", "１２" })
            Rejected(empty, Request(value), Access(), MaterialIntentStatus.Invalid);
        Rejected(empty, Request() with { Unit = "m" }, Access(), MaterialIntentStatus.Invalid);
        Rejected(empty, Request() with { Unit = "ST" }, Access(), MaterialIntentStatus.Invalid);
        Rejected(empty, Request() with { Reason = " " }, Access(), MaterialIntentStatus.Invalid);
        foreach (var invalid in new[] { Pin with { AccountAvailable = -1m }, Pin with { LabelFree = 0.0000001m },
                     Pin with { AccountAvailable = StockRules.Maximum + 1m }, Pin with { Unit = "EUR" } })
            Rejected(empty, Request(pin: invalid), Access(match: Match with { Pin = invalid }), MaterialIntentStatus.Unavailable);

        var label = Label with { Serial = "abc", Batch = "lot-1" };
        var pin = Pin with { TrackingRevision = 2, NeedsSerial = true, NeedsBatch = true, Serial = "ABC",
            Batch = "LOT-1", AccountAvailable = 1m, LabelFree = 1m, Unit = "ST" };
        var tracking = new TrackingInfo(2, true, true, "synthetic", Id(4), DateTime.UnixEpoch);
        var source = Match with { Pin = pin, Label = label, Tracking = tracking };
        var access = Access(match: source);
        Pending(empty.Prepare(Request("1", pin: pin), access), 1m, 0m);
        Rejected(empty, Request("0.5", pin: pin), access, MaterialIntentStatus.Invalid);
        Rejected(empty, Request("2", pin: pin), access, MaterialIntentStatus.Invalid);
        Rejected(empty, Request("1", pin: pin), Access(match: source with { Label = label with { Serial = "other" } }), MaterialIntentStatus.Unavailable);
        Rejected(empty, Request("1", pin: pin), Access(match: source with { Label = label with { Batch = null } }), MaterialIntentStatus.Unavailable);
        Rejected(empty, Request("1", pin: pin), Access(match: source with { Tracking = null }), MaterialIntentStatus.Unavailable);
        Assert.Empty(empty.History);
    }

    [Fact]
    public void DecimalBoundaryAndPlaceQuantityNeverRoundOrPickAnotherLocation()
    {
        var empty = new MobileMaterialIntents(Scope);
        var pin = Pin with { AccountAvailable = StockRules.Maximum, LabelFree = StockRules.Maximum };
        var source = Match with { Pin = pin };
        Pending(empty.Prepare(Request("999999999.999999", pin: pin), Access(match: source)), StockRules.Maximum, 0m);
        pin = pin with { LabelFree = 0.000001m };
        source = source with { Pin = pin };
        Pending(empty.Prepare(Request("0.000001", pin: pin), Access(match: source)), 0.000001m, 0m);
        Rejected(empty, Request("0.000002", pin: pin), Access(match: source), MaterialIntentStatus.Shortage, 0.000001m);
        // The same scan at two admissible places is not enough to auto-pick one.
        var otherPlace = source with { Pin = pin with { PlaceId = Id(99), LabelFree = 10m } };
        Assert.Equal(MaterialIntentStatus.Unavailable, empty.Resolve(Barcode,
            Access(match: source) with { Matches = [source, otherPlace] }).Status);
        Assert.Empty(empty.History);
    }
}
