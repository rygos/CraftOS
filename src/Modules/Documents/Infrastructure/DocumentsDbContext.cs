using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.Documents;

internal sealed record ArticleFile(Guid TenantId, Guid Id, Guid VariantId, string Name, string Format,
    string Attribution, string Digest, byte[] Content, Guid ActorId, DateTime OccurredAt,
    DateTime? WithdrawnAt, Guid? WithdrawnBy);

public sealed class DocumentsDbContext(DbContextOptions<DocumentsDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "documents"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "documents"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("documents");
        DocumentModel.Configure(builder);
        TemplateModel.Configure(builder);
        SearchSegment.Configure(builder);
        builder.Entity<ArticleFile>(table =>
        {
            table.ToTable("article_file", t =>
            {
                t.HasCheckConstraint("ck_article_file_format", "format IN ('png','pdf')");
                t.HasCheckConstraint("ck_article_file_size", "octet_length(content) BETWEEN 8 AND 524288");
                t.HasCheckConstraint("ck_article_file_rights", "length(btrim(attribution)) > 0");
                t.HasCheckConstraint("ck_article_file_withdrawn", "(withdrawn_at IS NULL) = (withdrawn_by IS NULL)");
            });
            table.HasKey(c => new { c.TenantId, c.Id }).HasName("pk_article_file");
            table.Property(c => c.TenantId).HasColumnName("tenant_id");
            table.Property(c => c.Id).HasColumnName("id");
            table.Property(c => c.VariantId).HasColumnName("variant_id");
            table.Property(c => c.Name).HasColumnName("name").HasMaxLength(140);
            table.Property(c => c.Format).HasColumnName("format").HasMaxLength(12);
            table.Property(c => c.Attribution).HasColumnName("attribution").HasMaxLength(180);
            table.Property(c => c.Digest).HasColumnName("digest").HasMaxLength(64);
            table.Property(c => c.Content).HasColumnName("content");
            table.Property(c => c.ActorId).HasColumnName("actor_id");
            table.Property(c => c.OccurredAt).HasColumnName("occurred_at");
            table.Property(c => c.WithdrawnAt).HasColumnName("withdrawn_at").IsConcurrencyToken();
            table.Property(c => c.WithdrawnBy).HasColumnName("withdrawn_by");
            table.HasIndex(c => new { c.TenantId, c.VariantId, c.Id })
                .HasDatabaseName("ix_article_file_variant");
            table.HasIndex(c => new { c.TenantId, c.VariantId, c.Digest }).IsUnique()
                .HasFilter("withdrawn_at IS NULL").HasDatabaseName("ux_article_file_active");
        });
    }
}

public sealed class DocumentsDesignTimeFactory : IDesignTimeDbContextFactory<DocumentsDbContext>
{
    public DocumentsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<DocumentsDbContext>();
        DocumentsDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new DocumentsDbContext(options.Options);
    }
}
