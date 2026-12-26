using CraftOS.Billing.Infrastructure;
using CraftOS.Inventory.Infrastructure;
using CraftOS.Purchasing.Infrastructure;
using CraftOS.CRM;
using CraftOS.HumanResources;
using CraftOS.Scheduling;
using CraftOS.TimeTracking;
using CraftOS.Payroll;
using CraftOS.Catalog;
using CraftOS.Documents;
using CraftOS.AssetManagement;
using CraftOS.Projects;
using CraftOS.Sales.Infrastructure;
using CraftOS.Communication;
using CraftOS.CustomerPortal;
using CraftOS.Host.Persistence;
using CraftOS.Host.Migrator;
using CraftOS.Identity;
using CraftOS.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;

try
{
    if (args is not ([] or ["first-admin"]) ||
        (args.Length == 0 && Environment.GetEnvironmentVariable("CRAFTOS_FIRST_ADMIN_FILE") is not null))
        throw new InvalidOperationException();
    using var setup = args.Length == 1 ? new FirstSetup() : null;
    await using var source = setup?.OpenSource();
    var options = new DbContextOptionsBuilder<HostDbContext>();
    if (source is null)
        HostDbContext.Configure(options, DatabaseAccess.ReadFile(Environment.GetEnvironmentVariable("CRAFTOS_DB_MIGRATION_FILE"),
            DatabaseAccess.MigrationRole).ConnectionString);
    else options.UseNpgsql(source, pg => pg.MigrationsHistoryTable("__ef_migrations_history", HostDbContext.Schema));
    await using var database = new HostDbContext(options.Options);
    // Pin one non-pooled session across EF, the advisory lock, and SET ROLE.
    await database.Database.OpenConnectionAsync();
    var roleOk = await database.Database.SqlQuery<bool>($"""
        SELECT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = current_user AND current_user = session_user
            AND rolname = {DatabaseAccess.MigrationRole} AND NOT rolsuper AND NOT rolbypassrls
            AND NOT rolcreaterole AND NOT rolcreatedb AND NOT rolreplication
            AND pg_catalog.pg_has_role(current_user, 'craftos_identity_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_crm_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_catalog_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_documents_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_assets_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_projects_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_billing_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_inventory_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_personnel_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_scheduling_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_time_tracking_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_payroll_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_purchasing_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_sales_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_communication_owner', 'SET')
            AND pg_catalog.pg_has_role(current_user, 'craftos_portal_owner', 'SET')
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
    if (setup is not null) await setup.RequireApproval(database, true);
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
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_catalog_owner;");
    var catalogOptions = new DbContextOptionsBuilder<CatalogDbContext>();
    CatalogDbContext.Configure(catalogOptions, database.Database.GetDbConnection());
    await using var catalog = new CatalogDbContext(catalogOptions.Options);
    var catalogPending = await catalog.Database.GetPendingMigrationsAsync();
    await catalog.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_documents_owner;");
    var documentsOptions = new DbContextOptionsBuilder<DocumentsDbContext>();
    DocumentsDbContext.Configure(documentsOptions, database.Database.GetDbConnection());
    await using var documents = new DocumentsDbContext(documentsOptions.Options);
    var documentsPending = await documents.Database.GetPendingMigrationsAsync();
    await documents.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_assets_owner;");
    var assetsOptions = new DbContextOptionsBuilder<AssetManagementDbContext>();
    AssetManagementDbContext.Configure(assetsOptions, database.Database.GetDbConnection());
    await using var assets = new AssetManagementDbContext(assetsOptions.Options);
    var assetsPending = await assets.Database.GetPendingMigrationsAsync();
    await assets.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_projects_owner;");
    var projectsOptions = new DbContextOptionsBuilder<ProjectsDbContext>();
    ProjectsDbContext.Configure(projectsOptions, database.Database.GetDbConnection());
    await using var projects = new ProjectsDbContext(projectsOptions.Options);
    var projectsPending = await projects.Database.GetPendingMigrationsAsync();
    await projects.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_sales_owner;");
    var salesOptions = new DbContextOptionsBuilder<SalesDbContext>();
    SalesDbContext.Configure(salesOptions, database.Database.GetDbConnection());
    await using var sales = new SalesDbContext(salesOptions.Options);
    var salesPending = await sales.Database.GetPendingMigrationsAsync();
    await sales.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_communication_owner;");
    var communicationOptions = new DbContextOptionsBuilder<CommunicationDbContext>();
    CommunicationDbContext.Configure(communicationOptions, database.Database.GetDbConnection());
    await using var communication = new CommunicationDbContext(communicationOptions.Options);
    var communicationPending = await communication.Database.GetPendingMigrationsAsync();
    await communication.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_portal_owner;");
    var portalOptions = new DbContextOptionsBuilder<CustomerPortalDbContext>();
    CustomerPortalDbContext.Configure(portalOptions, database.Database.GetDbConnection());
    await using var portal = new CustomerPortalDbContext(portalOptions.Options);
    var portalPending = await portal.Database.GetPendingMigrationsAsync();
    await portal.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_billing_owner;");
    var billingOptions = new DbContextOptionsBuilder<BillingDbContext>();
    BillingDbContext.Configure(billingOptions, database.Database.GetDbConnection());
    await using var billing = new BillingDbContext(billingOptions.Options);
    var billingPending = await billing.Database.GetPendingMigrationsAsync();
    await billing.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_inventory_owner;");
    var inventoryOptions = new DbContextOptionsBuilder<InventoryDbContext>();
    InventoryDbContext.Configure(inventoryOptions, database.Database.GetDbConnection());
    await using var inventory = new InventoryDbContext(inventoryOptions.Options);
    var inventoryPending = await inventory.Database.GetPendingMigrationsAsync();
    await inventory.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_purchasing_owner;");
    var purchasingOptions = new DbContextOptionsBuilder<PurchasingDbContext>();
    PurchasingDbContext.Configure(purchasingOptions, database.Database.GetDbConnection());
    await using var purchasing = new PurchasingDbContext(purchasingOptions.Options);
    var purchasingPending = await purchasing.Database.GetPendingMigrationsAsync();
    await purchasing.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_scheduling_owner;");
    var schedulingOptions = new DbContextOptionsBuilder<SchedulingDbContext>();
    SchedulingDbContext.Configure(schedulingOptions, database.Database.GetDbConnection());
    await using var scheduling = new SchedulingDbContext(schedulingOptions.Options);
    var schedulingPending = await scheduling.Database.GetPendingMigrationsAsync();
    await scheduling.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_personnel_owner;");
    var humanResourcesOptions = new DbContextOptionsBuilder<HumanResourcesDbContext>();
    HumanResourcesDbContext.Configure(humanResourcesOptions, database.Database.GetDbConnection());
    await using var humanResources = new HumanResourcesDbContext(humanResourcesOptions.Options);
    var humanResourcesPending = await humanResources.Database.GetPendingMigrationsAsync();
    await humanResources.Database.MigrateAsync();
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_time_tracking_owner;");
    var timeTrackingOptions = new DbContextOptionsBuilder<TimeTrackingDbContext>();
    TimeTrackingDbContext.Configure(timeTrackingOptions, database.Database.GetDbConnection());
    await using var timeTracking = new TimeTrackingDbContext(timeTrackingOptions.Options);
    var timeTrackingPending = await timeTracking.Database.GetPendingMigrationsAsync();
    await timeTracking.Database.MigrateAsync();
    await PeriodProjectionUpgrade.Complete(timeTracking);
    await database.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_payroll_owner;");
    var payrollOptions = new DbContextOptionsBuilder<PayrollDbContext>();
    PayrollDbContext.Configure(payrollOptions, database.Database.GetDbConnection());
    await using var payroll = new PayrollDbContext(payrollOptions.Options);
    var payrollPending = await payroll.Database.GetPendingMigrationsAsync();
    await payroll.Database.MigrateAsync();
    if (setup is not null) await setup.Complete(identity);
    var applied = pending.Concat(modulePending).Concat(identityPending).Concat(crmPending)
        .Concat(catalogPending).Concat(documentsPending).Concat(assetsPending)
        .Concat(projectsPending).Concat(salesPending).Concat(communicationPending).Concat(portalPending).Concat(billingPending)
        .Concat(inventoryPending).Concat(purchasingPending).Concat(humanResourcesPending).Concat(schedulingPending)
        .Concat(timeTrackingPending).Concat(payrollPending).ToArray();
    Console.WriteLine(applied.Length == 0 ? "CraftOS Migrator: schema current." : $"CraftOS Migrator: applied {string.Join(", ", applied)}.");
    return 0;
}
catch (Exception) when (args.Length > 0)
{
    Console.Error.WriteLine("CraftOS Migrator: maintenance refused or incomplete. Keep the installation isolated.");
    return 1;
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
