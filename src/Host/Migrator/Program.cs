using CraftOS.CRM;
using CraftOS.Host.Persistence;
using CraftOS.Identity;
using CraftOS.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;

try
{
    var settings = DatabaseAccess.ReadFile(Environment.GetEnvironmentVariable("CRAFTOS_DB_MIGRATION_FILE"), DatabaseAccess.MigrationRole);
    var options = new DbContextOptionsBuilder<HostDbContext>();
    HostDbContext.Configure(options, settings.ConnectionString);
    await using var database = new HostDbContext(options.Options);
    // Pin one non-pooled session across EF, the advisory lock, and SET ROLE.
    await database.Database.OpenConnectionAsync();
    var roleOk = await database.Database.SqlQuery<bool>($"""
        SELECT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = current_user AND current_user = session_user
            AND rolname = {DatabaseAccess.MigrationRole} AND NOT rolsuper AND NOT rolbypassrls
            AND NOT rolcreaterole AND NOT rolcreatedb AND NOT rolreplication
            AND pg_catalog.pg_has_role(current_user, 'craftos_identity_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_crm_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_tenancy_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_host_owner', 'SET')) AS "Value"
        """).SingleAsync();
    if (!roleOk)
        throw new InvalidOperationException("The configured migration role is not permitted.");

    // Fixed lock namespace scoped to this PostgreSQL database; the owning session
    // releases it on close, including any exception. No request path runs migrations.
    var locked = await database.Database.SqlQueryRaw<bool>(
        "SELECT pg_catalog.pg_try_advisory_lock(147546112, 7) AS \"Value\"").ToListAsync();
    if (!locked.Single())
    {
        Console.Error.WriteLine("CraftOS Migrator: another migration is active.");
        return 2;
    }
    await database.Database.ExecuteSqlRawAsync("SET lock_timeout = '4s'; SET statement_timeout = '9s'; SET ROLE craftos_host_owner;");
    var pending = (await database.Database.GetPendingMigrationsAsync()).ToArray();
    await database.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_tenancy_owner;");
    var moduleOptions = new DbContextOptionsBuilder<TenancyDbContext>();
    TenancyDbContext.Configure(moduleOptions, database.Database.GetDbConnection());
    await using var tenancy = new TenancyDbContext(moduleOptions.Options);
    var modulePending = await tenancy.Database.GetPendingMigrationsAsync();
    await tenancy.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_identity_owner;");
    var identityOptions = new DbContextOptionsBuilder<IdentityDbContext>();
    IdentityDbContext.Configure(identityOptions, database.Database.GetDbConnection());
    await using var identity = new IdentityDbContext(identityOptions.Options);
    var identityPending = await identity.Database.GetPendingMigrationsAsync();
    await identity.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_crm_owner;");
    var crmOptions = new DbContextOptionsBuilder<CrmDbContext>();
    CrmDbContext.Configure(crmOptions, database.Database.GetDbConnection());
    await using var crm = new CrmDbContext(crmOptions.Options);
    var crmPending = await crm.Database.GetPendingMigrationsAsync();
    await crm.Database.MigrateAsync();
    var applied = pending.Concat(modulePending).Concat(identityPending).Concat(crmPending).ToArray();
    Console.WriteLine(applied.Length == 0 ? "CraftOS Migrator: schema current." : $"CraftOS Migrator: applied {string.Join(", ", applied)}.");
    return 0;
}
catch (InvalidOperationException)
{
    Console.Error.WriteLine("CraftOS Migrator: configuration or migration rejected.");
    return 1;
}
catch (PostgresException error)
{
    Console.Error.WriteLine($"CraftOS Migrator: PostgreSQL rejected the operation (SQLSTATE {error.SqlState}).");
    return 1;
}
catch (Exception error) when (error is NpgsqlException or TimeoutException or OperationCanceledException)
{
    Console.Error.WriteLine("CraftOS Migrator: database unavailable or operation timed out.");
    return 1;
}
