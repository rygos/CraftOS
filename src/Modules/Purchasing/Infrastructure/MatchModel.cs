using Microsoft.EntityFrameworkCore;

namespace CraftOS.Purchasing.Infrastructure;

internal sealed record MatchedInvoice(Guid TenantId, Guid CompanyId, Guid OrderId, Guid IncomingId, string Content,
    Guid ActorId, DateTime OccurredAt);

public sealed partial class PurchasingDbContext
{
    private static void ConfigureMatches(ModelBuilder builder)
    {
        builder.Entity<MatchedInvoice>(row =>
        {
            OrderChild(row, "invoice_match");
            row.ToTable("invoice_match", t => t.HasCheckConstraint("ck_invoice_match",
                "length(content) > 2 AND (content::jsonb->>'IncomingId')::uuid IS NOT DISTINCT FROM incoming_id " +
                "AND (content::jsonb->>'OrderId')::uuid IS NOT DISTINCT FROM order_id " +
                "AND (content::jsonb->>'MatchedBy')::uuid IS NOT DISTINCT FROM actor_id"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.IncomingId }).HasName("pk_invoice_match");
            row.Property(r => r.IncomingId).HasColumnName("incoming_id");
            row.Property(r => r.Content).HasColumnName("content");
        });
    }
}
