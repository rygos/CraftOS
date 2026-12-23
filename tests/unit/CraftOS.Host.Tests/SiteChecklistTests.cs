using System.Collections.Immutable;
using System.Text;
using CraftOS.Documents;
using CraftOS.Documents.Contracts.V1;
using CraftOS.FieldService;
using CraftOS.Projects.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class SiteChecklistTests
{
    private static Guid Id() => Guid.NewGuid();

    // Synthetic boundary fixture. Real project and DMS contracts do not confer checklist rights.
    private static readonly AssignedOrderTask Task = new(Id(), Id(), Id(), "AU-308", Id());
    private static readonly WorkContext Context = new(Id(), Id(), Id(), Id(), Id(), Id(), Id(), 7,
        Task.TaskId, Task.PackageId, Task.OrderId, Task.SiteId);
    private static readonly WorkStep Step = new("Schritt dokumentiert", true);
    private static readonly ImmutableArray<ChecklistField> Fields =
    [
        new(Id(), Step.Title!, FieldKind.Step, true),
        new(Id(), "Rückfrage", FieldKind.YesNo, true),
        new(Id(), "Messwert", FieldKind.Number, true),
        new(Id(), "Ergebnis", FieldKind.Text, true),
        new(Id(), "Zusatz", FieldKind.Text, false)
    ];
    private static readonly ImmutableArray<FieldAnswer> Answers =
    [
        new(Fields[0].Id, Flag: Step.Done),
        new(Fields[1].Id, Flag: false),
        new(Fields[2].Id, Number: 0m),
        new(Fields[3].Id, Text: "Beispiel")
    ];

    private static ChecklistVersion Version(ChecklistKind kind = ChecklistKind.Installation) =>
        new(Context, Id(), 1, Id(), 2, kind);

    private static SheetRelease Release(ChecklistVersion version, string text = "Datenblatt", SheetVersion? prior = null)
    {
        var content = Encoding.UTF8.GetBytes(text);
        Assert.True(UploadRules.Matches("txt", content));
        var file = new FileEntry(Id(), (prior?.Version ?? 0) + 1, "datenblatt.txt", "txt", content.Length, "ready",
            DateTime.UnixEpoch, UploadRules.Hash(content), prior?.VersionId, null);
        var pin = new SheetVersion(prior?.DocumentId ?? Id(), file.Id, file.Version, file.Digest!);
        return new(version, pin, Released: file.State == "ready", MayRead: true, [.. content]);
    }

    private static void Denied(SiteChecklist list, ChecklistAccess? current)
    {
        foreach (var pin in list.Sheets) Assert.Null(list.ReadSheet(pin, current));
        var result = list.Complete(new(list.Version, Answers), current);
        Assert.Equal(ChecklistStatus.Denied, result.Status);
        Assert.Null(result.Completion);
    }

    [Theory]
    [InlineData("Installation")]
    [InlineData("Inspection")]
    [InlineData("Maintenance")]
    public void AReleasedSheetIsBoundToOneOrderAndTemplate(string name)
    {
        var key = Version(Enum.Parse<ChecklistKind>(name));
        var file = Release(key, "Datenblatt " + name);
        var list = new SiteChecklist(key, Fields, [file.Sheet]);
        var access = new ChecklistAccess(key, true, true, [file]);
        var draft = new ChecklistDraft(key, Answers);
        Assert.Equal(ChecklistStatus.Provisional, list.Preview(draft));
        Denied(list, null);
        Assert.Equal("Datenblatt " + name, Encoding.UTF8.GetString(list.ReadSheet(file.Sheet, access)!.Value.AsSpan()));
        var result = list.Complete(draft, access);
        Assert.Equal(ChecklistStatus.Completed, result.Status);
        var history = Assert.IsType<ChecklistCompletion>(result.Completion);
        Assert.Equal(key, history.Definition.Version);
        Assert.Equal(file.Sheet, Assert.Single(history.Definition.Sheets));
        Assert.Equal(Answers, history.Answers); // Explicit No and numeric zero are answers. The optional text is absent.

        Denied(list, access with { Assigned = false });
        Denied(list, access with { Sheets = [file with { MayRead = false }] });
        Denied(list, access with { Sheets = [file with { Released = false }] });
        Denied(list, access with { Sheets = [] });
        var readOnly = access with { MayComplete = false };
        Assert.NotNull(list.ReadSheet(file.Sheet, readOnly));
        Assert.Equal(ChecklistStatus.Denied, list.Complete(draft, readOnly).Status);
    }

    [Fact]
    public void AnOfflineDraftMustBeRecheckedAfterTheLastRead()
    {
        var key = Version(ChecklistKind.Inspection);
        var released = Release(key);
        var list = new SiteChecklist(key, Fields, [released.Sheet]);
        var draft = new ChecklistDraft(key, Answers);
        var access = new ChecklistAccess(key, true, true, [released]);
        Assert.NotNull(list.ReadSheet(released.Sheet, access));
        Assert.Equal(ChecklistStatus.Provisional, list.Preview(draft));
        Denied(list, null);
        var revoked = access with { Sheets = [released with { Released = false }] };
        Denied(list, revoked);
        Assert.Equal(ChecklistStatus.Provisional, list.Preview(draft));

        var reissued = revoked with { Sheets = [released with { Released = true }] };
        Assert.Equal(ChecklistStatus.Completed, list.Complete(draft, reissued).Status);
        Denied(list, revoked);
    }

    [Fact]
    public void IncompleteAndMalformedAnswersNeverComplete()
    {
        var key = Version();
        var sheet = Release(key);
        var list = new SiteChecklist(key, Fields, [sheet.Sheet]);
        var access = new ChecklistAccess(key, true, true, [sheet]);

        void Reject(ImmutableArray<FieldAnswer> values, ChecklistStatus expected = ChecklistStatus.Invalid)
        {
            var draft = new ChecklistDraft(key, values);
            Assert.Equal(expected, list.Preview(draft));
            var result = list.Complete(draft, access);
            Assert.Equal(expected, result.Status);
            Assert.Null(result.Completion);
        }

        Reject([], ChecklistStatus.Incomplete);
        for (var i = 0; i < Answers.Length; i++) Reject(Answers.RemoveAt(i), ChecklistStatus.Incomplete);
        Reject(Answers.SetItem(0, new(Fields[0].Id, Flag: false)), ChecklistStatus.Incomplete);
        Reject(Answers.SetItem(0, new(Fields[0].Id, Text: "true")));
        Reject(Answers.SetItem(1, new(Fields[1].Id)));
        Reject(Answers.SetItem(2, new(Fields[2].Id, Text: "0")));
        Reject(Answers.SetItem(2, new(Fields[2].Id, Number: 1m, Flag: true)));
        Reject(Answers.SetItem(3, new(Fields[3].Id, Text: " \t ")));
        Reject(Answers.Add(new(Fields[4].Id, Flag: false)));
        Reject(Answers.Add(Answers[0]));
        Reject(Answers.Add(new(Id(), Flag: true)));
    }

    [Fact]
    public void ListTemplateAssignmentAndDocumentReleaseMustAgree()
    {
        var key = Version();
        var file = Release(key);
        var list = new SiteChecklist(key, Fields, [file.Sheet]);
        var access = new ChecklistAccess(key, true, true, [file]);
        WorkContext[] otherScopes =
        [
            Context with { TenantId = Id() }, Context with { CompanyId = Id() }, Context with { BranchId = Id() },
            Context with { UserId = Id() }, Context with { MembershipId = Id() }, Context with { CustomerId = Id() },
            Context with { ProjectId = Id() }, Context with { PlanRevision = 8 }, Context with { TaskId = Id() },
            Context with { PackageId = Id() }, Context with { OrderId = Id() }, Context with { SiteId = Id() }
        ];
        ChecklistVersion[] others =
        [
            key with { ListId = Id() }, key with { Revision = 2 }, key with { TemplateId = Id() },
            key with { TemplateRevision = 3 }, key with { Kind = ChecklistKind.Maintenance },
            .. otherScopes.Select(scope => key with { Context = scope })
        ];
        foreach (var other in others)
        {
            var stale = new ChecklistDraft(other, Answers);
            Assert.Equal(ChecklistStatus.Conflict, list.Preview(stale));
            Assert.Equal(ChecklistStatus.Conflict, list.Complete(stale, access).Status);
            Denied(list, access with { For = other });
            Denied(list, access with { Sheets = [file with { For = other }] });
        }
    }

    [Fact]
    public void EmptyUnknownOrAmbiguousDefinitionsDoNotCreateAList()
    {
        var key = Version();
        var pin = Release(key).Sheet;
        foreach (var invalid in new[] { key with { Kind = (ChecklistKind)99 }, key with { Revision = 0 },
                     key with { TemplateRevision = -1 }, key with { TemplateId = Guid.Empty },
                     key with { ListId = Guid.Empty }, key with { Context = default } })
            Assert.Throws<ArgumentException>(() => new SiteChecklist(invalid, Fields, [pin]));
        Assert.Throws<ArgumentException>(() => new SiteChecklist(key, [], [pin]));
        Assert.Throws<ArgumentException>(() => new SiteChecklist(key, Fields.Add(Fields[0]), [pin]));
        Assert.Throws<ArgumentException>(() => new SiteChecklist(key, [Fields[0] with { Kind = default }], [pin]));
        Assert.Throws<ArgumentException>(() => new SiteChecklist(key, Fields, []));
        Assert.Throws<ArgumentException>(() => new SiteChecklist(key, Fields, [pin, pin with { VersionId = Id() }]));
        Assert.Throws<ArgumentException>(() => new SiteChecklist(key, Fields, [pin, pin with { DocumentId = Id() }]));
        Assert.Throws<ArgumentException>(() => new SiteChecklist(key, Fields, [pin with { Digest = "" }]));
    }

    [Fact]
    public void MixedRevisionsAndRevocationBlockTheWholeSetWithoutChangingHistory()
    {
        var key = Version(ChecklistKind.Maintenance);
        var first = Release(key, "A");
        var second = Release(key, "B");
        var list = new SiteChecklist(key, Fields, [first.Sheet, second.Sheet]);
        var access = new ChecklistAccess(key, true, true, [second, first]);
        var draft = new ChecklistDraft(key, Answers);
        var saved = Assert.IsType<ChecklistCompletion>(list.Complete(draft, access).Completion);

        Denied(list, access with { Sheets = [first] });
        Denied(list, access with { Sheets = [first, first] });
        Denied(list, access with { Sheets = [first, second with { Released = false }] });
        Denied(list, access with { Sheets = [first, second with { Content = first.Content }] });
        Denied(list, access with { Sheets = [first, second with { Content = [] }] });
        var next = key with { Revision = 2, TemplateRevision = 3 };
        var changed = Release(next, "B2", second.Sheet);
        Assert.Null(list.ReadSheet(changed.Sheet, access));
        foreach (var mismatch in new[] { changed.Sheet, second.Sheet with { Version = 2 },
                     second.Sheet with { VersionId = Id() }, second.Sheet with { DocumentId = Id() } })
            Denied(list, access with { Sheets = [first, second with { Sheet = mismatch }] });

        var updated = new SiteChecklist(next, Fields, [first.Sheet, changed.Sheet]);
        Denied(updated, access);
        Denied(updated, new(next, true, true, [first, changed]));
        var renewed = new ChecklistAccess(next, true, true, [first with { For = next }, changed]);
        Assert.Null(updated.ReadSheet(second.Sheet, renewed));
        Assert.Equal(ChecklistStatus.Conflict, updated.Complete(draft, renewed).Status);
        var fresh = updated.Complete(new(next, Answers), renewed);
        Assert.Equal(ChecklistStatus.Completed, fresh.Status);
        Assert.Equal(changed.Sheet, fresh.Completion!.Definition.Sheets[1]);
        Assert.Equal(key, saved.Definition.Version);
        Assert.Equal(second.Sheet, saved.Definition.Sheets[1]);
        Assert.Equal(Answers, saved.Answers);
        Denied(saved.Definition, renewed);
    }
}
