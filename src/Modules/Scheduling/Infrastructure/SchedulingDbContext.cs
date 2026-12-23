using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.Scheduling;

internal sealed record Appointment(Guid TenantId, Guid CompanyId, Guid Id, long Revision,
    Guid SeriesId, int Position, int Count, int EveryWeeks,
    DateOnly OriginalDay, Guid? EmployeeId, Guid? PrivateMemberId, DateTime StartUtc,
    DateTime EndUtc, bool Cancelled, string Content, Guid ActorId,
    DateTime OccurredAt);
internal sealed record TestEnvelope(Guid TenantId, Guid CompanyId, Guid AppointmentId, long Revision,
    string Kind, string Status, string? Destination, string? Message,
    Guid ActorId, DateTime OccurredAt);

internal sealed record ResourcePool(Guid TenantId, Guid CompanyId, Guid Id, long Revision,
    string Name, string Kind, int Capacity, Guid[] SharedWith,
    Guid ActorId, DateTime OccurredAt);
internal sealed record Allocation(Guid TenantId, Guid CompanyId, Guid AppointmentId, long Revision,
    Guid[] Members, string Content, Guid ActorId, DateTime OccurredAt);
internal sealed record ResourceUse(Guid TenantId, Guid CompanyId, Guid AppointmentId, long Revision,
    Guid ResourceId, Guid OwnerId, DateTime StartUtc, DateTime EndUtc,
    int Quantity, bool Cancelled, Guid ActorId, DateTime OccurredAt);
internal sealed record WeatherReport(Guid TenantId, Guid CompanyId, Guid Id, Guid BranchId,
    DateTime StartUtc, DateTime EndUtc, DateTime IssuedUtc, bool Rain,
    int Wind, int Temperature, Guid ActorId, DateTime OccurredAt);

public sealed partial class SchedulingDbContext(DbContextOptions<SchedulingDbContext> options) : DbContext(options)
{
    public static void Configure(DbContextOptionsBuilder options, System.Data.Common.DbConnection connection) =>
        options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "scheduling"));

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__ef_migrations_history", "scheduling"));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("scheduling");
        ConfigureMobileOrders(builder);
        builder.Entity<ResourcePool>(row =>
        {
            row.ToTable("resource_pool", t => t.HasCheckConstraint("ck_resource_pool", "revision > 0 AND capacity BETWEEN 1 AND 999 AND kind IN ('vehicle','tool','other') AND (kind <> 'vehicle' OR capacity = 1) AND NOT company_id = ANY(shared_with)"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id, r.Revision }).HasName("pk_resource_pool");
            row.HasIndex(r => new { r.TenantId, r.Id, r.Revision }).IsUnique().HasDatabaseName("ux_resource_id");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Name).HasColumnName("name").HasMaxLength(80);
            row.Property(r => r.Kind).HasColumnName("kind").HasMaxLength(16);
            row.Property(r => r.Capacity).HasColumnName("capacity");
            row.Property(r => r.SharedWith).HasColumnName("shared_with");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<Allocation>(row =>
        {
            row.ToTable("allocation", t => t.HasCheckConstraint("ck_allocation", "revision > 0 AND cardinality(members) > 0"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.AppointmentId, r.Revision }).HasName("pk_allocation");
            row.HasOne<Appointment>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.AppointmentId, r.Revision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_allocation_appointment");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.AppointmentId).HasColumnName("appointment_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Members).HasColumnName("members");
            row.Property(r => r.Content).HasColumnName("content").HasColumnType("jsonb");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<ResourceUse>(row =>
        {
            row.ToTable("resource_use", t => t.HasCheckConstraint("ck_resource_use", "revision > 0 AND start_utc < end_utc AND quantity BETWEEN 1 AND 999"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.AppointmentId, r.Revision, r.ResourceId }).HasName("pk_resource_use");
            row.HasOne<Allocation>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.AppointmentId, r.Revision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_use_allocation");
            row.HasIndex(r => new { r.TenantId, r.ResourceId, r.StartUtc }).HasDatabaseName("ix_use_resource");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.AppointmentId).HasColumnName("appointment_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.ResourceId).HasColumnName("resource_id");
            row.Property(r => r.OwnerId).HasColumnName("owner_id");
            row.Property(r => r.StartUtc).HasColumnName("start_utc");
            row.Property(r => r.EndUtc).HasColumnName("end_utc");
            row.Property(r => r.Quantity).HasColumnName("quantity");
            row.Property(r => r.Cancelled).HasColumnName("cancelled");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<WeatherReport>(row =>
        {
            row.ToTable("weather_report", t => t.HasCheckConstraint("ck_weather_report", "start_utc < end_utc AND issued_utc <= occurred_at AND wind BETWEEN 0 AND 300 AND temperature BETWEEN -80 AND 70"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id }).HasName("pk_weather_report");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.BranchId, r.StartUtc }).HasDatabaseName("ix_weather_start");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.BranchId).HasColumnName("branch_id");
            row.Property(r => r.StartUtc).HasColumnName("start_utc");
            row.Property(r => r.EndUtc).HasColumnName("end_utc");
            row.Property(r => r.IssuedUtc).HasColumnName("issued_utc");
            row.Property(r => r.Rain).HasColumnName("rain");
            row.Property(r => r.Wind).HasColumnName("wind");
            row.Property(r => r.Temperature).HasColumnName("temperature");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<Appointment>(row =>
        {
            row.ToTable("appointment", t => t.HasCheckConstraint("ck_appointment", "revision > 0 AND start_utc < end_utc AND position BETWEEN 1 AND count AND count BETWEEN 1 AND 52 AND every_weeks BETWEEN 1 AND 4 AND (private_member_id IS NULL OR employee_id IS NOT NULL)"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.Id, r.Revision }).HasName("pk_appointment");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.SeriesId, r.Position, r.Revision })
                .IsUnique().HasDatabaseName("ux_appointment_occurrence");
            row.HasIndex(r => new { r.TenantId, r.CompanyId, r.StartUtc }).HasDatabaseName("ix_appointment_start");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.SeriesId).HasColumnName("series_id");
            row.Property(r => r.Position).HasColumnName("position");
            row.Property(r => r.Count).HasColumnName("count");
            row.Property(r => r.EveryWeeks).HasColumnName("every_weeks");
            row.Property(r => r.OriginalDay).HasColumnName("original_day");
            row.Property(r => r.EmployeeId).HasColumnName("employee_id");
            row.Property(r => r.PrivateMemberId).HasColumnName("private_member_id");
            row.Property(r => r.StartUtc).HasColumnName("start_utc");
            row.Property(r => r.EndUtc).HasColumnName("end_utc");
            row.Property(r => r.Cancelled).HasColumnName("cancelled");
            row.Property(r => r.Content).HasColumnName("content").HasColumnType("jsonb");
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
        builder.Entity<TestEnvelope>(row =>
        {
            row.ToTable("test_envelope", t => t.HasCheckConstraint("ck_test_envelope", "kind IN ('confirmation','change','cancellation') AND status IN ('delivered','disabled','blocked','failed') AND (status = 'delivered') = (message IS NOT NULL AND destination IS NOT NULL)"));
            row.HasKey(r => new { r.TenantId, r.CompanyId, r.AppointmentId, r.Revision }).HasName("pk_test_envelope");
            row.HasOne<Appointment>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId, r.AppointmentId, r.Revision })
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_envelope_appointment");
            row.Property(r => r.TenantId).HasColumnName("tenant_id");
            row.Property(r => r.CompanyId).HasColumnName("company_id");
            row.Property(r => r.AppointmentId).HasColumnName("appointment_id");
            row.Property(r => r.Revision).HasColumnName("revision");
            row.Property(r => r.Kind).HasColumnName("kind").HasMaxLength(16);
            row.Property(r => r.Status).HasColumnName("status").HasMaxLength(16);
            row.Property(r => r.Destination).HasColumnName("destination").HasMaxLength(254);
            row.Property(r => r.Message).HasColumnName("message").HasMaxLength(350);
            row.Property(r => r.ActorId).HasColumnName("actor_id");
            row.Property(r => r.OccurredAt).HasColumnName("occurred_at");
        });
    }
}

public sealed class SchedulingDesignTimeFactory : IDesignTimeDbContextFactory<SchedulingDbContext>
{
    public SchedulingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SchedulingDbContext>();
        SchedulingDbContext.Configure(options, new Npgsql.NpgsqlConnection());
        return new SchedulingDbContext(options.Options);
    }
}
