using System.Text.Json.Serialization;

namespace CraftOS.CRM.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AddNote(string? Body, [property: JsonRequired] bool Private);
public sealed record NoteView(Guid Id, string Body, bool Private, DateTime OccurredAt);
public sealed record NotePage(NoteView[] Items, Guid? Next);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewGroup(string? Code, string? Label);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SelectGroup([property: JsonRequired] Guid? GroupId, DateOnly Since);
public sealed record GroupView(Guid Id, string Code, string Label);
public sealed record GroupPage(GroupView[] Items, Guid? Next);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewRate(string? Code, string? Currency, string? Amount, [property: JsonRequired] int DiscountBps,
    DateOnly Since, DateOnly? Until);
public sealed record RateView(Guid Id, string Code, string Currency, string Amount, int DiscountBps,
    DateOnly Since, DateOnly? Until);
public sealed record TermsAt(DateOnly Date, GroupView? Group, RateView? GroupRate, RateView? CustomerRate, string? Source);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenLead(string? Title, DateOnly FollowUp);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MoveLead(long Revision, string? Stage, string? Qualification, DateOnly? FollowUp);
public sealed record LeadView(Guid Id, Guid CustomerId, string Title, string Stage, string? Qualification,
    DateOnly? FollowUp, long Revision);
public sealed record LeadPage(LeadView[] Items, Guid? Next);
public sealed record FollowUp(Guid Id, Guid CustomerId, string Customer, string Title, DateOnly Due);
public sealed record FollowUps(int Total, FollowUp[] Items);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AddRating(Guid RequestId, int Score, string? Comment);
public sealed record RatingView(Guid Id, int Score, string? Comment, DateTime OccurredAt);
public sealed record RatingPage(RatingView[] Items, long Count, long Stars, Guid? Next);

public interface ICustomerSales
{
    Task<NoteView> Note(Guid tenantId, Guid customerId, AddNote input, CancellationToken ct);
    Task<NotePage> Notes(Guid tenantId, Guid customerId, Guid? after, CancellationToken ct);
    Task<NoteView> NoteById(Guid tenantId, Guid customerId, Guid id, CancellationToken ct);
    Task<GroupPage> Groups(Guid tenantId, Guid? after, CancellationToken ct);
    Task<GroupView> CreateGroup(Guid tenantId, NewGroup input, CancellationToken ct);
    Task SetGroup(Guid tenantId, Guid customerId, SelectGroup input, CancellationToken ct);
    Task<RateView> CreateRate(Guid tenantId, Guid? customerId, Guid? groupId, NewRate input, CancellationToken ct);
    Task<TermsAt> Terms(Guid tenantId, Guid customerId, string code, string currency, DateOnly date, CancellationToken ct);
    Task<LeadView> Start(Guid tenantId, Guid customerId, OpenLead input, CancellationToken ct);
    Task<FollowUps> Upcoming(Guid tenantId, DateOnly through, CancellationToken ct);
    Task<LeadPage> Leads(Guid tenantId, Guid? customerId, DateOnly? dueBy, Guid? after, CancellationToken ct);
    Task<LeadView> Move(Guid tenantId, Guid customerId, Guid id, MoveLead input, CancellationToken ct);
    Task<RatingView> Feedback(Guid tenantId, Guid customerId, AddRating input, CancellationToken ct);
    Task<RatingPage> Ratings(Guid tenantId, Guid customerId, Guid? after, CancellationToken ct);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreditSetup(long Revision, [property: JsonRequired] bool Enabled, string? Provider,
    string? Approval, string? Basis, string? Purpose, int RetentionDays);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CheckRequest(string? Reference, long Revision);
public sealed record CreditProfile(long Revision, bool Available, bool Enabled, bool CanConfigure,
    string? Provider, string? Approval, string? Basis, string? Purpose, int? RetentionDays);
public sealed record TestQuery(string Reference);
public sealed record CheckReceipt(string Result, string[] Fields);

public interface ICreditAdapter
{
    bool Available { get; }
    Task<CheckReceipt> Send(TestQuery query, CancellationToken ct);
}

public interface ICreditService
{
    Task<CreditProfile> ReadProfile(Guid tenantId, CancellationToken ct);
    Task<CreditProfile> SetProfile(Guid tenantId, CreditSetup input, CancellationToken ct);
    Task<CheckReceipt> Check(Guid tenantId, Guid customerId, CheckRequest request, CancellationToken ct);
}
