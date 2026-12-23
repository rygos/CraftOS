using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Postgres;

// Only opaque message positions live here, in the consuming module's own schema.
// The business data, branch and actor stay in the separately scoped receipt.
public sealed record InboxPosition(Guid TenantId, Guid CompanyId, Guid SeriesId, Guid MessageId,
    long Version, Guid? PreviousId, string Binding)
{
    // Salt the receiver's immutable routing key with the random first message ID.
    // The technical index never contains a personnel ID or a raw business key.
    public static string Bind(Guid seriesId, string key) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{seriesId:N}/{key}")));

    public static void Configure(ModelBuilder builder) =>
        builder.Entity<InboxPosition>(row =>
        {
            row.ToTable("inbox_position", t =>
            {
                t.HasCheckConstraint("ck_inbox_ids",
                    "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (tenant_id, company_id, series_id, message_id)");
                t.HasCheckConstraint("ck_inbox_version", "version > 0 AND (previous_id IS NULL) = (series_id = message_id) " +
                    "AND (previous_id IS NULL OR (version > 1 AND previous_id <> message_id))");
            });
            row.HasKey(p => new { p.TenantId, p.CompanyId, p.MessageId }).HasName("pk_inbox_position");
            row.HasAlternateKey(p => new { p.TenantId, p.CompanyId, p.SeriesId, p.MessageId }).HasName("ak_inbox_series");
            row.HasOne<InboxPosition>().WithMany().HasForeignKey(p => new { p.TenantId, p.CompanyId, p.SeriesId, p.PreviousId })
                .HasPrincipalKey(p => new { p.TenantId, p.CompanyId, p.SeriesId, p.MessageId })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_inbox_previous");
            row.HasIndex(p => new { p.TenantId, p.CompanyId, p.SeriesId, p.Version })
                .IsUnique().HasDatabaseName("ux_inbox_version");
            row.HasIndex(p => new { p.TenantId, p.CompanyId, p.SeriesId, p.PreviousId })
                .IsUnique().HasDatabaseName("ux_inbox_previous");
            row.Property(p => p.TenantId).HasColumnName("tenant_id");
            row.Property(p => p.CompanyId).HasColumnName("company_id");
            row.Property(p => p.SeriesId).HasColumnName("series_id");
            row.Property(p => p.MessageId).HasColumnName("message_id").ValueGeneratedNever();
            row.Property(p => p.Binding).HasColumnName("binding").HasMaxLength(64);
            row.Property(p => p.Version).HasColumnName("version");
            row.Property(p => p.PreviousId).HasColumnName("previous_id");
        });

    // The caller has authenticated the recipient and holds its transaction at
    // READ COMMITTED. Append the receipt in that same transaction or roll both back.
    public async Task<(bool Replay, bool Current)> Accept(DbContext db, Guid branch, CancellationToken ct)
    {
        if (TenantId == Guid.Empty || CompanyId == Guid.Empty || branch == Guid.Empty || SeriesId == Guid.Empty ||
            MessageId == Guid.Empty || Binding is not { Length: 64 } || PreviousId == Guid.Empty || PreviousId == MessageId || Version <= 0 ||
            (PreviousId is null) != (SeriesId == MessageId)) throw Conflict();

        var key = $"{TenantId:N}/{CompanyId:N}/{SeriesId:N}";
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.company_id', {CompanyId.ToString()}, true),
                   set_config('craftos.branch_id', {branch.ToString()}, true),
                   set_config('craftos.series_id', {SeriesId.ToString()}, true),
                   set_config('craftos.message_id', {MessageId.ToString()}, true),
                   pg_advisory_xact_lock(hashtext(current_setting('craftos.operation')), hashtext({key}))
            """, ct);

        var series = db.Set<InboxPosition>().AsNoTracking().Where(p =>
            p.TenantId == TenantId && p.CompanyId == CompanyId && p.SeriesId == SeriesId);
        var latest = await series.OrderByDescending(p => p.Version).FirstOrDefaultAsync(ct);
        var prior = await series.SingleOrDefaultAsync(p => p.MessageId == MessageId, ct);
        if (prior is not null)
        {
            if (prior != this) throw Conflict();
            return (true, latest == prior);
        }
        // Rejected or withdrawn versions need no message. The last confirmed one does.
        if (latest?.MessageId != PreviousId || latest?.Version >= Version ||
            latest is not null && latest.Binding != Binding) throw Conflict();
        db.Add(this);
        return (false, true);
    }
}
