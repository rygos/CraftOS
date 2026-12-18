using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Api;
using CraftOS.Context;
using CraftOS.Integrations;
using CraftOS.Purchasing;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Host;

internal sealed class IdsConnect(ITenantGate gate, RequestActor login, IConfiguration configuration,
    ICartIntake office, CartSessions sessions, TestSupplierMailbox mailbox) : IIdsConnect
{
    private ShopOwner Owner(ModuleActor actor, Guid company) =>
        new(actor.TenantId, company, actor.UserId, actor.MembershipId, login.AccessId);

    private Uri? Shop(ModuleActor actor, Guid company, Guid supplier, string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var web) ||
            web.UserInfo != "" || origin != web.GetLeftPart(UriPartial.Authority)) throw Forbidden();
        var address = configuration[$"Ids:Shops:{actor.TenantId:N}:{company:N}:{supplier:N}"];
        if (address == null && mailbox.Enabled && actor.Can("purchasing.orders.test") &&
            web.Scheme == "http" && web.Host is "127.0.0.1" or "localhost" or "[::1]") return null;
        if (web.Scheme != "https" || origin != configuration["Ids:Origin"] ||
            !Uri.TryCreate(address, UriKind.Absolute, out var shop) || shop.Scheme != "https" ||
            shop.UserInfo != "" || shop.Query != "" || shop.Fragment != "" || shop.IsLoopback ||
            !shop.IsWellFormedOriginalString()) throw Unavailable();
        return shop;
    }

    private static void CheckTest(ModuleActor actor, ShopSession session)
    {
        if (session.ShopUrl == null && !actor.Can("purchasing.orders.test")) throw Forbidden();
    }

    public Task<ShopSession> Open(Guid tenant, Guid company, OpenShop input, string origin, CancellationToken ct) =>
        gate.WithActor(tenant, async actor =>
        {
            var supplier = await office.Partner(tenant, company, input.SupplierId, ct);
            return sessions.Open(Owner(actor, company), supplier, origin, Shop(actor, company, supplier.Id, origin));
        }, ct);

    public bool Receive(string token, string origin, string content) =>
        sessions.Receive(token, origin, supplier =>
        {
            var file = IdsXml.Read(content) ?? throw Invalid();
            if (file.Supplier != null && SupplierRules.Number(file.Supplier) != supplier.Number) throw Invalid();
            var items = file.Items.Select((row, i) => CartRules.Normalize(new(Guid.NewGuid(), i + 1,
                row.Article, row.Quantity, row.Unit, row.NetPrice, row.PriceBasis, row.Title, row.Notice))).ToArray();
            CartRules.CheckAmounts(items);
            return new(SupplierRules.Date(file.Issued), items);
        });

    private static string? Digest(CartReview review) => review.Total == null ? null :
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(review)));

    public Task<ShopDraft> Review(Guid tenant, Guid company, Guid session, CancellationToken ct) =>
        gate.WithActor<ShopDraft>(tenant, async actor =>
        {
            var owner = Owner(actor, company);
            var state = sessions.Read(owner, session);
            CheckTest(actor, state.Session);
            var supplier = state.Session.Supplier;
            if (state.Basket == null || state.DemandIds != null)
            {
                if (supplier != await office.Partner(tenant, company, supplier.Id, ct)) throw Conflict();
                return new(state.Basket?.Issued, null, null, state.DemandIds);
            }
            var report = await office.Review(tenant, company, supplier, state.Basket.Items, ct);
            var digest = Digest(report);
            sessions.Reviewed(owner, session, digest);
            return new(state.Basket.Issued, report, digest, null);
        }, ct);

    public Task<Guid[]> Take(Guid tenant, Guid company, Guid session, TakeCart input, CancellationToken ct) =>
        gate.WithActor(tenant, async actor =>
        {
            var owner = Owner(actor, company);
            var state = sessions.Read(owner, session);
            CheckTest(actor, state.Session);
            if (state.Session.Supplier != await office.Partner(tenant, company, input.SupplierId, ct)) throw Conflict();
            return await sessions.Take(owner, session, input, async (supplier, basket) =>
            {
                var report = await office.Review(tenant, company, supplier, basket.Items, ct);
                if (Digest(report) != input.Digest) throw Conflict();
                return await office.Adopt(tenant, company,
                    new(session, basket.Issued, report, input.NeededBy, input.Warehouse), ct);
            });
        }, ct);

    public Task Cancel(Guid tenant, Guid company, Guid session, CancellationToken ct) =>
        gate.WithActor(tenant, actor =>
        {
            sessions.Cancel(Owner(actor, company), session);
            return Task.FromResult(true);
        }, ct);
}
