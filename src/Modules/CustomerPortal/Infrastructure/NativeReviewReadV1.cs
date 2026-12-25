using System.Collections.Immutable;
using CraftOS.CRM.Contracts.V1;

namespace CraftOS.CustomerPortal;

// In-process equality only. The type identifies the native portal source;
// the private exact scope and grant identity distinguish even identical
// scores/times on the same order. No public raw identity or serialization
// contract, no bearer, and no stable serialized hash is provided.
internal sealed class NativeReviewKey : IEquatable<NativeReviewKey>
{
    private readonly Guid _tenant, _customer, _company, _grant;

    internal NativeReviewKey(Guid tenantId, Guid customerId, Guid companyId, Guid grantId) =>
        (_tenant, _customer, _company, _grant) = (tenantId, customerId, companyId, grantId);

    public bool Equals(NativeReviewKey? other) => other is not null &&
        (_tenant, _customer, _company, _grant) == (other._tenant, other._customer, other._company, other._grant);
    public override bool Equals(object? obj) => obj is NativeReviewKey key && Equals(key);
    public override int GetHashCode() => HashCode.Combine(_tenant, _customer, _company, _grant);
    public override string ToString() => nameof(NativeReviewKey);
}

// Only the authorized module query may obtain its technical position after
// checking the current exact tenant/customer/company and actor/membership.
// There is no public constructor/type/field or transport representation.
internal sealed class NativeReviewCursor
{
    private readonly Guid _tenant, _customer, _company, _actor, _membership, _grant;

    internal NativeReviewCursor(Guid tenantId, Guid customerId, Guid companyId, Guid actorId, Guid membershipId, Guid grantId) =>
        (_tenant, _customer, _company, _actor, _membership, _grant) =
            (tenantId, customerId, companyId, actorId, membershipId, grantId);

    internal Guid Position(Guid tenant, Guid customer, Guid company, Guid actor, Guid membership) =>
        _grant != Guid.Empty && (_tenant, _customer, _company, _actor, _membership) ==
            (tenant, customer, company, actor, membership)
            ? _grant : throw new CustomerException(CustomerError.Invalid);

    public override string ToString() => nameof(NativeReviewCursor);
}

// The canonical transfer channel is not evidence of the natural person's identity.
// FeedbackLink is reserved for a separately approved activation; no current
// read accepts it and neither value proves the author.
internal enum NativeReviewOrigin
{
    AccountSession = 1,
    FeedbackLink = 2,
}

internal static class NativeReviewOriginRules
{
    internal static NativeReviewOrigin FromInertStorage(string? value) =>
        value == "account-session" ? NativeReviewOrigin.AccountSession :
            throw new CustomerException(CustomerError.Conflict);
}

// Internal properties only: never used as public response DTOs.
internal sealed class NativeReviewRow
{
    internal NativeReviewRow(NativeReviewKey key, Guid orderId, int score, DateTime submittedAtUtc,
        NativeReviewOrigin origin)
    {
        if (origin != NativeReviewOrigin.AccountSession) throw new CustomerException(CustomerError.Conflict);
        (Key, OrderId, Score, SubmittedAtUtc, Origin) = (key, orderId, score, submittedAtUtc, origin);
    }
    internal NativeReviewKey Key { get; }
    internal Guid OrderId { get; }
    internal int Score { get; }
    internal DateTime SubmittedAtUtc { get; }
    internal NativeReviewOrigin Origin { get; }
    public override string ToString() => nameof(NativeReviewRow);
}

internal sealed class NativeReviewPage
{
    internal NativeReviewPage(long count, ImmutableArray<NativeReviewRow> items, NativeReviewCursor? next) =>
        (Count, Items, Next) = (count, items, next);
    internal long Count { get; }
    internal ImmutableArray<NativeReviewRow> Items { get; }
    internal NativeReviewCursor? Next { get; }
    public override string ToString() => nameof(NativeReviewPage);
}
