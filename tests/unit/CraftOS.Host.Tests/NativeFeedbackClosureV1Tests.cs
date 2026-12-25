using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects;
using CraftOS.Projects.Contracts.V1;
using Xunit;
using static CraftOS.Projects.NativeFeedbackClosureV1;

namespace CraftOS.Host.Tests;

public sealed class NativeFeedbackClosureV1Tests
{
    private static readonly Guid Tenant = new("10000000-0000-4000-8000-000000000001");
    private static readonly Guid Company = new("20000000-0000-4000-8000-000000000001");
    private static readonly Guid Customer = new("30000000-0000-4000-8000-000000000001");
    private static readonly Guid Project = new("40000000-0000-4000-8000-000000000001");
    private static readonly Guid Actor = new("50000000-0000-4000-8000-000000000001");
    private static readonly Guid Membership = new("60000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = new("70000000-0000-4000-8000-000000000001");
    private static readonly DateTime ClosedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234567);
    private static Binding Expected() => new(Tenant, Company, Customer, Project);

    private static ActivityRights Activity() => new(
        ReadHistory: false, ReadOrders: false, EditOrders: false,
        ReadMessages: false, EditMessages: false, ReadTenantMessages: false,
        EditTenantMessages: false, ReadNotes: false, EditNotes: false,
        ReadPrices: false, EditPrices: false, ReadPipeline: false,
        EditPipeline: false, CheckCredit: false, ReadFeedback: false,
        EditFeedback: false, ShareCase: false, ReadProjects: true,
        EditProjects: false, ReadOrderBasis: false, ManageOrderNumbers: false,
        ConfirmOrders: false, SendOrderConfirmations: false, ReadProjectTime: true,
        ReadProjectCosts: true, MaintainProjectValues: false, AuthorizeProjectValues: false,
        ManageContractors: false, CloseProjects: false, ManageDeadlines: false,
        ReviewDeadlines: false, ReadInternalTasks: false, EditInternalTasks: false,
        ReadContracts: false, EditContracts: false, SendContracts: false,
        ReadSecurities: false, ManageSecurities: false, ReadDeeds: false,
        ReleaseSecurities: false, PaySecurities: false, ReadInspections: false,
        RecordInspections: false, ReadInspectionProof: false, ManageDefects: false,
        ReportRepairs: false, VerifyRepairs: false, ManageWarranty: false,
        ReadProjectPhotos: false);

    private static CustomerScope Scope(Binding? binding = null)
    {
        var source = binding ?? Expected();
        return new(source.TenantId, Actor, Membership,
            new(false, false, false, false, false, new(true, false, false, false), Activity()),
            [new(source.CompanyId, "Synthetic company")], false);
    }

    private static ProjectFile File(Binding? binding = null)
    {
        var source = binding ?? Expected();
        var report = new ProjectResult([], []);
        return new(new(source.ProjectId, source.CustomerId, source.CompanyId, "TEST", "Synthetic project"),
            17, null, [], [], [], [], [], report, true,
            new(17, 16, Actor, ClosedAt, "Synthetic private text", report),
            new(false, false, true, true, true, false, false, false, false, false, false),
            null, false, new([], [], [], []));
    }

    private static JournalHeader Header(Binding? binding = null) =>
        new(binding ?? Expected(), "close", 17, ClosedAt);

    private static Descriptor? ProjectFrom(ProjectFile file, CustomerScope? scope = null, JournalHeader? header = null) =>
        FromBoundEvidence(Expected(), scope ?? Scope(), file, header ?? Header());

    [Fact]
    public void CompleteBoundEvidenceProducesOnlyTheStableCloseDescriptor()
    {
        var result = FromBoundEvidence(Expected(), Scope(), File(), Header());
        Assert.NotNull(result);
        Assert.Equal(Expected(), result.For);
        Assert.Equal(17, result.Revision);
        Assert.Equal(16, result.DataRevision);
        Assert.Equal(ClosedAt.Ticks, result.OccurredAtUtc.Ticks);
        Assert.Equal(DateTimeKind.Utc, result.OccurredAtUtc.Kind);
        Assert.Equal(Project.ToString("D"), result.RecordId);
        Assert.Equal("close/17", result.EventId);
    }

    [Fact]
    public void AFileAloneCannotEstablishTheBoundEvidence()
    {
        Assert.Null(FromBoundEvidence(null, Scope(), File(), Header()));
        Assert.Null(FromBoundEvidence(Expected(), null, File(), Header()));
        Assert.Null(FromBoundEvidence(Expected(), Scope(), null, Header()));
        Assert.Null(FromBoundEvidence(Expected(), Scope(), File(), null));
        Assert.Null(FromBoundEvidence(Expected(), Scope(), File(), Header() with { For = null! }));
    }

    [Fact]
    public void EveryExpectedBindingIdentityMustBeNonempty()
    {
        var expected = Expected();
        foreach (var bad in new[]
        {
            expected with { TenantId = Guid.Empty },
            expected with { CompanyId = Guid.Empty },
            expected with { CustomerId = Guid.Empty },
            expected with { ProjectId = Guid.Empty }
        })
            Assert.Null(FromBoundEvidence(bad, Scope(bad), File(bad), Header(bad)));
    }

    [Fact]
    public void EveryJournalHeaderIdentityMustMatchTheExplicitBinding()
    {
        var expected = Expected();
        foreach (var bad in new[]
        {
            expected with { TenantId = Other },
            expected with { CompanyId = Other },
            expected with { CustomerId = Other },
            expected with { ProjectId = Other },
            expected with { TenantId = Guid.Empty },
            expected with { CompanyId = Guid.Empty },
            expected with { CustomerId = Guid.Empty },
            expected with { ProjectId = Guid.Empty }
        })
            Assert.Null(ProjectFrom(File(), header: Header(bad)));
    }

    [Fact]
    public void ReturnedProjectCustomerAndCompanyMustMatchTheBinding()
    {
        var expected = Expected();
        foreach (var bad in new[]
        {
            expected with { CompanyId = Other },
            expected with { CustomerId = Other },
            expected with { ProjectId = Other },
            expected with { CompanyId = Guid.Empty },
            expected with { CustomerId = Guid.Empty },
            expected with { ProjectId = Guid.Empty }
        })
            Assert.Null(ProjectFrom(File(bad)));
        Assert.Null(ProjectFrom(File() with { Project = null! }));
    }

    [Fact]
    public void TenantActorMembershipAndUnambiguousCompanyAccessMustBePresent()
    {
        var scope = Scope();
        foreach (var bad in new[]
        {
            scope with { TenantId = Guid.Empty },
            scope with { TenantId = Other },
            scope with { ActorId = Guid.Empty },
            scope with { MembershipId = Guid.Empty },
            scope with { Companies = [] },
            scope with { Companies = [new(Other, "Other")] },
            scope with { Companies = [new(Company, "One"), new(Company, "Two")] },
            scope with { Companies = [new(Company, "One"), new(Guid.Empty, "Invalid")] },
            scope with { Companies = [new(Company, "One"), null!] },
            scope with { Companies = null! }
        })
            Assert.Null(ProjectFrom(File(), bad));
    }

    [Fact]
    public void CurrentSourceDisclosureRightsCannotBeInferredFromCreatorStatus()
    {
        var scope = Scope() with { Creator = true };
        var rights = scope.Rights;
        foreach (var denied in new[]
        {
            rights with { Activity = rights.Activity with { ReadProjects = false } },
            rights with { Activity = rights.Activity with { ReadProjectTime = false } },
            rights with { Activity = rights.Activity with { ReadProjectCosts = false } },
            rights with { Properties = rights.Properties with { Read = false } },
            rights with { Activity = null! },
            rights with { Properties = null! },
            null!
        })
            Assert.Null(ProjectFrom(File(), scope with { Rights = denied }));
    }

    [Fact]
    public void PartialSiteSpecificOrUndisclosedCloseViewsAreRejected()
    {
        var file = File();
        foreach (var bad in new[]
        {
            file with { Partial = true },
            file with { SiteId = Other },
            file with { SiteId = Guid.Empty },
            file with { Closed = false },
            file with { Closure = null },
            file with { Rights = file.Rights with { Time = false } },
            file with { Rights = file.Rights with { Costs = false } },
            file with { Rights = file.Rights with { Properties = false } },
            file with { Rights = null! }
        })
            Assert.Null(ProjectFrom(bad));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Close")]
    [InlineData("close ")]
    [InlineData("handover")]
    [InlineData("defect")]
    public void OnlyTheExactCloseJournalKindIsAccepted(string? kind) =>
        Assert.Null(ProjectFrom(File(), header: Header() with { Kind = kind }));

    [Fact]
    public void RevisionMustMatchTheUniqueCloseAndItsPrecedingData()
    {
        var file = File();
        var close = file.Closure!;
        foreach (var bad in new[]
        {
            close with { Revision = 0, DataRevision = -1 },
            close with { Revision = -1, DataRevision = -2 },
            close with { DataRevision = -1 },
            close with { DataRevision = 17 },
            close with { DataRevision = 15 },
            close with { Revision = 18, DataRevision = 17 }
        })
            Assert.Null(ProjectFrom(file with { Closure = bad }));
        Assert.Null(ProjectFrom(file with { Revision = 16 }));
        Assert.Null(ProjectFrom(file with { Revision = 0 }));
        Assert.Null(ProjectFrom(file, header: Header() with { Revision = 16 }));
        Assert.Null(ProjectFrom(file, header: Header() with { Revision = 18 }));
    }

    [Fact]
    public void UtcTimeMustBeExactNonSentinelAndMatchTheJournal()
    {
        var file = File();
        var close = file.Closure!;
        foreach (var bad in new[]
        {
            DateTime.SpecifyKind(ClosedAt, DateTimeKind.Local),
            DateTime.SpecifyKind(ClosedAt, DateTimeKind.Unspecified),
            DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc),
            DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc)
        })
        {
            Assert.Null(ProjectFrom(file with { Closure = close with { OccurredAt = bad } },
                header: Header() with { OccurredAtUtc = bad }));
            Assert.Null(ProjectFrom(file, header: Header() with { OccurredAtUtc = bad }));
        }
        Assert.Null(ProjectFrom(file, header: Header() with { OccurredAtUtc = ClosedAt.AddTicks(1) }));
        Assert.Null(ProjectFrom(file with { Closure = close with { OccurredAt = ClosedAt.AddTicks(-1) } }));
    }

    [Fact]
    public void LaterInspectionFileRevisionDoesNotChangeTheCloseIdentity()
    {
        var file = File();
        var first = ProjectFrom(file);
        Assert.NotNull(first);
        Assert.Equal(first, ProjectFrom(file));
        Assert.Equal(first, ProjectFrom(file with { Revision = 18 }));
        Assert.Equal(first, ProjectFrom(file with { Revision = 42 }));
    }

    [Fact]
    public void SameCloseRevisionDoesNotIdentifyOtherScopedProjects()
    {
        var first = FromBoundEvidence(Expected(), Scope(), File(), Header());
        Assert.NotNull(first);
        foreach (var other in new[]
        {
            Expected() with { TenantId = Other },
            Expected() with { CompanyId = Other },
            Expected() with { CustomerId = Other },
            Expected() with { ProjectId = Other }
        })
        {
            var result = FromBoundEvidence(other, Scope(other), File(other), Header(other));
            Assert.NotNull(result);
            Assert.NotEqual(first, result);
            Assert.Equal(other, result.For);
            Assert.Equal(other.ProjectId.ToString("D"), result.RecordId);
            Assert.Equal(first.EventId, result.EventId);
        }
    }

    [Fact]
    public void DescriptorAndDiagnosticsDoNotContainProtectedPayloadOrCallerIdentity()
    {
        var file = File();
        var result = ProjectFrom(file);
        Assert.NotNull(result);
        // This is a minimal identity projection, not equality or validation of a
        // closure's protected report payload. It must not copy those fields.
        var close = file.Closure!;
        Assert.Equal(result, ProjectFrom(file with { Closure = close with
        {
            ActorId = Other,
            Note = "Another private note",
            Report = new([new("cost", null, "EUR", "1.00", "2.00", "1.00", 0, [Other])], [])
        }}));
        Assert.Equal(nameof(Descriptor), result.ToString());
        Assert.Equal(nameof(Binding), result.For.ToString());
        Assert.Equal(nameof(JournalHeader), Header().ToString());
        var properties = typeof(Descriptor).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "DataRevision", "For", "OccurredAtUtc", "Revision" }, properties);
        var bindingProperties = typeof(Binding).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "CompanyId", "CustomerId", "ProjectId", "TenantId" }, bindingProperties);
    }
}
