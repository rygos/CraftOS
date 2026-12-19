using CraftOS.Purchasing.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class PurchasingEndpoints
{
    public static void MapPurchasing(this IEndpointRouteBuilder endpoints)
    {
        var purchasing = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/purchasing")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(32768)).WithTags("Purchasing");
        var suppliers = purchasing.MapGroup("/suppliers");
        suppliers.MapGet("", (Guid tenantId, string? term, Guid? after, ISuppliers directory, CancellationToken ct) =>
            directory.List(tenantId, term, after, ct));
        suppliers.MapPost("", (Guid tenantId, AddSupplier input, ISuppliers directory, CancellationToken ct) =>
            directory.Register(tenantId, input, ct));
        suppliers.MapGet("/{id:guid}", (Guid tenantId, Guid id, ISuppliers directory, CancellationToken ct) =>
            directory.Read(tenantId, id, ct));
        suppliers.MapPost("/{id:guid}", (Guid tenantId, Guid id, UpdateSupplier input, ISuppliers directory, CancellationToken ct) =>
            directory.Update(tenantId, id, input, ct));
        suppliers.MapGet("/{id:guid}/article", (Guid tenantId, Guid id, string number, ISuppliers directory,
            CancellationToken ct) => directory.Article(tenantId, id, number, ct));

        var company = purchasing.MapGroup("/companies/{companyId:guid}/suppliers/{id:guid}");
        company.MapGet("", (Guid tenantId, Guid companyId, Guid id, DateOnly on, ISuppliers directory, CancellationToken ct) =>
            directory.Profile(tenantId, companyId, id, on, ct));
        company.MapPost("/reviews", (Guid tenantId, Guid companyId, Guid id, RateSupplier input, ISuppliers directory,
            CancellationToken ct) => directory.Rate(tenantId, companyId, id, input, ct));
        company.MapPost("/agreements", (Guid tenantId, Guid companyId, Guid id, SetAgreement input, ISuppliers directory,
            CancellationToken ct) => directory.Agree(tenantId, companyId, id, input, ct));

        purchasing.MapGet("/access", (Guid tenantId,
            IPurchaseOrders orders, CancellationToken ct) =>
            orders.Access(tenantId, ct));
        var office = purchasing.MapGroup("/companies/{companyId:guid}");
        office.MapPost("/inquiries/options", (Guid tenantId, Guid companyId, InquiryTarget input,
            IPriceInquiries inquiries, CancellationToken ct) => inquiries.Options(tenantId, companyId, input, ct));
        office.MapPost("/inquiries", (Guid tenantId, Guid companyId, AskSuppliers input,
            IPriceInquiries inquiries, CancellationToken ct) => inquiries.Compare(tenantId, companyId, input, ct));
        office.MapGet("/deliveries", (Guid tenantId, Guid companyId, bool? late, bool? complete, DateOnly? date, Guid? after,
            IGoodsReceipts goods, CancellationToken ct) =>
            goods.Due(tenantId, companyId, late ?? false, complete ?? false, date, after, ct));
        var delivery = office.MapGroup("/orders/{orderId:guid}/deliveries/{demandId:guid}");
        delivery.MapGet("", (Guid tenantId, Guid companyId, Guid orderId, Guid demandId, IGoodsReceipts goods,
            CancellationToken ct) => goods.Delivery(tenantId, companyId, orderId, demandId, ct));
        delivery.MapPost("/dates", (Guid tenantId, Guid companyId, Guid orderId, Guid demandId, SetDeliveryDate input,
            IGoodsReceipts goods, CancellationToken ct) => goods.Promise(tenantId, companyId, orderId, demandId, input, ct));
        delivery.MapPost("/receipts", (Guid tenantId, Guid companyId, Guid orderId, Guid demandId, ReceiveGoods input,
            IGoodsReceipts goods, CancellationToken ct) => goods.Receive(tenantId, companyId, orderId, demandId, input, ct));
        delivery.MapPost("/receipts/{receiptId:guid}/checks", (Guid tenantId, Guid companyId, Guid orderId,
            Guid demandId, Guid receiptId, InspectGoods input, IGoodsReceipts goods, CancellationToken ct) =>
            goods.Inspect(tenantId, companyId, orderId, demandId, receiptId, input, ct));
        delivery.MapPost("/receipts/{receiptId:guid}/postings", (Guid tenantId, Guid companyId, Guid orderId,
            Guid demandId, Guid receiptId, AcceptStock input, IGoodsReceipts goods, CancellationToken ct) =>
            goods.Book(tenantId, companyId, orderId, demandId, receiptId, input, ct));
        var claims = delivery.MapGroup("/receipts/{receiptId:guid}/claims");
        claims.MapGet("", (Guid tenantId, Guid companyId, Guid orderId, Guid demandId, Guid receiptId,
            ISupplierClaims service, CancellationToken ct) =>
            service.Claims(tenantId, companyId, orderId, demandId, receiptId, ct));
        claims.MapPost("", (Guid tenantId, Guid companyId, Guid orderId, Guid demandId, Guid receiptId,
            OpenClaim input, ISupplierClaims service, CancellationToken ct) =>
            service.OpenComplaint(tenantId, companyId, orderId, demandId, receiptId, input, ct));
        claims.MapPost("/{claimId:guid}/returns", (Guid tenantId, Guid companyId, Guid orderId, Guid demandId,
            Guid receiptId, Guid claimId, ShipClaim input, ISupplierClaims service, CancellationToken ct) =>
            service.Dispatch(tenantId, companyId, orderId, demandId, receiptId, claimId, input, ct));
        claims.MapPost("/{claimId:guid}/steps", (Guid tenantId, Guid companyId, Guid orderId, Guid demandId,
            Guid receiptId, Guid claimId, ChangeClaim input, ISupplierClaims service, CancellationToken ct) =>
            service.RecordDecision(tenantId, companyId, orderId, demandId, receiptId, claimId, input, ct));
        office.MapGet("/board", (Guid tenantId, Guid companyId,
            IPurchaseOrders orders, CancellationToken ct) =>
            orders.Board(tenantId, companyId, ct));
        office.MapGet("/demands", (Guid tenantId, Guid companyId,
            Guid? after, IPurchaseOrders orders, CancellationToken ct) =>
            orders.Open(tenantId, companyId, after, ct));
        office.MapGet("/orders", (Guid tenantId, Guid companyId,
            Guid? after, IPurchaseOrders orders, CancellationToken ct) =>
            orders.List(tenantId, companyId, after, ct));
        office.MapPost("/limit", (Guid tenantId, Guid companyId,
            SetPurchaseLimit input, IPurchaseOrders orders, CancellationToken ct) =>
            orders.SetLimit(tenantId, companyId, input, ct));
        office.MapGet("/projects", (Guid tenantId, Guid companyId,
            string? term, Guid? after, IPurchaseOrders orders, CancellationToken ct) =>
            orders.Projects(tenantId, companyId, term, after, ct));
        office.MapGet("/projects/{customerId:guid}/{projectId:guid}", (Guid tenantId, Guid companyId,
            Guid customerId, Guid projectId, IPurchaseOrders orders, CancellationToken ct) =>
            orders.Plan(tenantId, companyId, customerId, projectId, ct));
        office.MapPost("/demands", (Guid tenantId, Guid companyId,
            AddDemand input, IPurchaseOrders orders, CancellationToken ct) =>
            orders.Add(tenantId, companyId, input, ct));
        office.MapPost("/orders", (Guid tenantId, Guid companyId,
            StartPurchase input, IPurchaseOrders orders, CancellationToken ct) =>
            orders.Start(tenantId, companyId, input, ct));
        office.MapGet("/orders/{id:guid}", (Guid tenantId, Guid companyId, Guid id,
            IPurchaseOrders orders, CancellationToken ct) =>
            orders.Read(tenantId, companyId, id, ct));
        office.MapPost("/orders/{id:guid}/revisions", (Guid tenantId, Guid companyId, Guid id,
            RevisePurchase input, IPurchaseOrders orders, CancellationToken ct) =>
            orders.Revise(tenantId, companyId, id, input, ct));
        office.MapPost("/orders/{id:guid}/approvals", (Guid tenantId, Guid companyId, Guid id,
            ApprovePurchase input, IPurchaseOrders orders, CancellationToken ct) =>
            orders.Approve(tenantId, companyId, id, input, ct));
        office.MapPost("/orders/{id:guid}/transmissions", (Guid tenantId, Guid companyId, Guid id,
            SendPurchase input, IPurchaseOrders orders, CancellationToken ct) =>
            orders.Send(tenantId, companyId, id, input, ct));
        office.MapPost("/orders/{id:guid}/verification", (Guid tenantId, Guid companyId, Guid id,
            VerifyReceipt input, IPurchaseOrders orders, CancellationToken ct) =>
            orders.Verify(tenantId, companyId, id, input, ct));
        office.MapPost("/orders/{id:guid}/replies", (Guid tenantId, Guid companyId, Guid id,
            PurchaseReply input, IPurchaseOrders orders, CancellationToken ct) =>
            orders.Reply(tenantId, companyId, id, input, ct));
    }
}
