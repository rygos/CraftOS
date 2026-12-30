using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using CraftOS.Api;
using CraftOS.Context;
using CraftOS.Billing;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Billing.Infrastructure;
using CraftOS.Inventory;
using CraftOS.Purchasing;
using CraftOS.Inventory.Contracts.V1;
using CraftOS.Purchasing.Contracts.V1;
using CraftOS.Inventory.Infrastructure;
using CraftOS.Purchasing.Infrastructure;
using CraftOS.CRM;
using CraftOS.CRM.Contracts.V1;
using CraftOS.HumanResources;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Scheduling;
using CraftOS.Scheduling.Contracts.V1;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using CraftOS.Catalog;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Sales.Contracts.V1;
using CraftOS.Sales.Infrastructure;
using CraftOS.Documents;
using CraftOS.Documents.Contracts.V1;
using CraftOS.AssetManagement;
using CraftOS.AssetManagement.Contracts.V1;
using CraftOS.Projects;
using CraftOS.Projects.Contracts.V1;
using CraftOS.Communication;
using CraftOS.Communication.Contracts.V1;
using CraftOS.CustomerPortal;
using CraftOS.CustomerPortal.Contracts.V1;
using CraftOS.Host;
using CraftOS.Host.Persistence;
using CraftOS.Identity;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});
// The direct peer is authoritative. This host has no configured trusted proxy chain.
if (string.Equals(builder.Configuration["FORWARDEDHEADERS_ENABLED"], "true", StringComparison.OrdinalIgnoreCase)
    || string.Equals(builder.Configuration["ASPNETCORE_FORWARDEDHEADERS_ENABLED"], "true", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("CraftOS Host: automatic address forwarding is not supported.");
    return 1;
}
var connectionFile = builder.Configuration["CRAFTOS_DB_RUNTIME_FILE"];
NpgsqlConnectionStringBuilder settings;
try
{
    settings = DatabaseAccess.ReadFile(connectionFile, DatabaseAccess.RuntimeRole);
}
catch (InvalidOperationException error)
{
    Console.Error.WriteLine($"CraftOS Host: {error.Message}");
    return 1;
}

if (!Monitoring.Configure(builder))
{
    Console.Error.WriteLine("CraftOS Host: CRAFTOS_OTLP_ENDPOINT must be an HTTP loopback origin with a non-privileged port.");
    return 1;
}
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi("v1");
// A portal grant can stay locked while Projects commits a decision. Bound all five pools to 95 connections.
settings.MaxPoolSize = 19;
var identityConnection = new NpgsqlConnectionStringBuilder(settings.ConnectionString)
{
    ApplicationName = "CraftOS.Identity"
}.ConnectionString;
var crmConnection = new NpgsqlConnectionStringBuilder(settings.ConnectionString)
{
    ApplicationName = "CraftOS.CRM"
}.ConnectionString;
var portalConnection = new NpgsqlConnectionStringBuilder(settings.ConnectionString)
{
    ApplicationName = "CraftOS.CustomerPortal"
}.ConnectionString;
var sourceConnection = new NpgsqlConnectionStringBuilder(settings.ConnectionString)
{
    ApplicationName = "CraftOS.ActivitySources"
}.ConnectionString;
builder.Services.AddDbContext<HostDbContext>(options => HostDbContext.Configure(options, settings.ConnectionString));
builder.Services.AddScoped(_ => new NpgsqlConnection(settings.ConnectionString));
builder.Services.AddDbContext<TenancyDbContext>((services, options) =>
    TenancyDbContext.Configure(options, services.GetRequiredService<NpgsqlConnection>()));
builder.Services.AddDbContext<IdentityDbContext>(options => IdentityDbContext.Configure(options, identityConnection));
builder.Services.AddDbContext<CrmDbContext>(options => CrmDbContext.Configure(options, crmConnection));
builder.Services.AddDbContext<HumanResourcesDbContext>(options => HumanResourcesDbContext.Configure(options, sourceConnection));
builder.Services.AddScoped<IEmployeeDirectory, EmployeeDirectory>();
builder.Services.AddScoped<IQualificationDirectory, EmployeeDirectory>();
builder.Services.AddScoped<IAbsenceDirectory, EmployeeDirectory>();
builder.Services.AddScoped<IWorkModelDirectory, EmployeeDirectory>();
builder.Services.AddScoped<IOwnWorkModels, EmployeeDirectory>();
builder.Services.AddScoped<IPlanningAvailability, EmployeeDirectory>();
builder.Services.AddScoped<IWorkplaceDirectory, WorkplaceDirectory>();
builder.Services.AddDbContext<SchedulingDbContext>(options => SchedulingDbContext.Configure(options, sourceConnection));
builder.Services.AddScoped<IDedicatedCalendarSession, DedicatedCalendarSession>();
builder.Services.AddScoped<IAppointmentCalendar, AppointmentCalendar>();
builder.Services.AddScoped<IRoutePreview, RoutePreview>();
builder.Services.AddScoped<IResourcePlanning, AppointmentCalendar>();
builder.Services.AddScoped<IPlanningRoster, EmployeeDirectory>();
builder.Services.AddScoped<IPlanningQualifications, EmployeeDirectory>();
builder.Services.AddScoped<IOwnTimeEmployee, EmployeeDirectory>();
builder.Services.AddScoped<ICorrectionEmployee, EmployeeDirectory>();
builder.Services.AddScoped<ICompanyBinding, TenantService>();
builder.Services.AddScoped<ICorrectionScope, TimeCorrectionScope>();
builder.Services.AddDbContext<TimeTrackingDbContext>(options => TimeTrackingDbContext.Configure(options, sourceConnection));
builder.Services.AddScoped<OwnTimesheets>();
builder.Services.AddScoped<IOwnTimesheets>(s => s.GetRequiredService<OwnTimesheets>());
builder.Services.AddScoped<IOwnAttendanceReceipts, OwnAttendanceReceipts>();
builder.Services.AddScoped<IOwnAttendanceGuard, OfflineAttendanceGuard>();
builder.Services.AddScoped<IOwnAttendanceWorkplace, EmployeeDirectory>();
builder.Services.AddScoped<IOwnAllocations, OwnAllocations>();
builder.Services.AddScoped<ITimeCorrections, TimeCorrections>();
builder.Services.AddScoped<ITimePeriods, TimePeriods>();
builder.Services.AddPeriodDeliveries(sourceConnection);
builder.Services.AddScoped<IOwnWorkDay, OwnWorkDay>();
builder.Services.AddScoped<IWorkWarningStaff, EmployeeDirectory>();
builder.Services.AddScoped<IWarningAccounts, WarningAccounts>();
builder.Services.AddScoped<IWorkWarnings, WorkWarnings>();
builder.Services.AddScoped<ITimeProjects, TimeProjects>();
builder.Services.AddDbContext<CatalogDbContext>(options => CatalogDbContext.Configure(options, sourceConnection));
builder.Services.AddScoped<IProductCatalog, CatalogService>();
builder.Services.AddScoped<ICatalogPricing, CatalogService>();
builder.Services.AddScoped<IAssemblies, CatalogService>();
builder.Services.AddScoped<IAssemblyNumberSeries, CatalogService>();
builder.Services.AddScoped<ICatalogAssignments, CatalogAssignments>();
builder.Services.AddDbContext<DocumentsDbContext>(options => DocumentsDbContext.Configure(options, sourceConnection));
builder.Services.AddScoped<IVariantMedia, MediaService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IUploadScanner, ClamScanner>();
builder.Services.AddSingleton<IDocumentProcessor, LocalDocumentProcessor>();
builder.Services.AddSingleton<IDocumentObjects, DocumentObjects>();
builder.Services.AddScoped<IDocumentTargets, DocumentTargets>();
builder.Services.AddScoped<IDocuments, DocumentService>();
builder.Services.AddScoped<IForms, FormService>();
builder.Services.AddScoped<IGlobalSearch, GlobalSearch>();
builder.Services.AddScoped<IWorkspaceNavigation, WorkspaceNavigation>();
builder.Services.AddScoped<ICustomerTransfers, CustomerService>();
builder.Services.AddScoped<ICatalogTransfers, CatalogService>();
builder.Services.AddScoped<ITransfers, TransferService>();
builder.Services.AddScoped<IFormSources, FormSources>();
builder.Services.AddScoped<IPublicationDirectory, TenantService>();
builder.Services.AddSingleton<IFormRules, FormRules>();
builder.Services.AddSingleton<IPdfPrinter, LetterPrinter>();
builder.Services.AddSingleton<IEstimatePrinter, LetterPrinter>();
builder.Services.AddDbContext<AssetManagementDbContext>(options => AssetManagementDbContext.Configure(options, sourceConnection));
builder.Services.AddScoped<IAssetComponents, AssetService>();
builder.Services.AddDbContext<ProjectsDbContext>(options => ProjectsDbContext.Configure(options, sourceConnection));
builder.Services.AddScoped<IOrderRegister, OrderRegister>();
builder.Services.AddScoped<IOrderContracts, OrderRegister>();
builder.Services.AddScoped<IOrderConversion, OrderRegister>();
builder.Services.AddScoped<IProjectSources, ProjectSources>();
builder.Services.AddScoped<IOrderDocuments, OrderRegister>();
builder.Services.AddSingleton<IConfirmationPrinter, LetterPrinter>();
builder.Services.AddScoped<IAcceptedOffers, QuoteService>();
builder.Services.AddScoped<IProjectDirectory, OrderRegister>();
builder.Services.AddScoped<IProjectWork, OrderRegister>();
builder.Services.AddScoped<IProjectActivities, OrderRegister>();
builder.Services.AddScoped<IAssignedOrders, OrderRegister>();
builder.Services.AddScoped<IOwnWorkplace, EmployeeDirectory>();
builder.Services.AddScoped<AssignedOrderReader>();
builder.Services.AddScoped<IActiveSession, ActiveSession>();
builder.Services.AddScoped<IDispatchTasks, OrderRegister>();
builder.Services.AddScoped<IMobileWorkforce, EmployeeDirectory>();
builder.Services.AddScoped<IMobileOrderSource, MobileOrderSource>();
builder.Services.AddScoped<IMobileOrders, MobileOrders>();
builder.Services.AddScoped<IProjectInspections, OrderRegister>();
builder.Services.AddScoped<IInspectionPhotos, InspectionPhotos>();
builder.Services.AddSingleton<IInspectionSeal, InspectionSeal>();
builder.Services.AddDbContext<CommunicationDbContext>(options => CommunicationDbContext.Configure(options, sourceConnection));
builder.Services.AddScoped<IMessageStore, MessageStore>();
builder.Services.AddScoped<IInternalTasks, MessageStore>();
builder.Services.AddScoped<ITaskDirectory, TaskDirectory>();
builder.Services.AddDbContext<CustomerPortalDbContext>(options => CustomerPortalDbContext.Configure(options, portalConnection));
builder.Services.AddScoped<ICustomerCases, CaseService>();
builder.Services.AddScoped<IContractGrants, ContractGrants>();
builder.Services.AddScoped<ICustomerAccess, CustomerAccess>();
builder.Services.AddScoped<ITenantGate, TenantGate>();
builder.Services.AddScoped<ICustomerLink, CustomerService>();
builder.Services.AddScoped<ICustomerHistory, CustomerService>();
builder.Services.AddScoped<IActivityFeed, ActivityFeedReader>();
builder.Services.AddScoped<ICustomerSales, CustomerService>();
builder.Services.AddScoped<ICreditService, CustomerService>();
builder.Services.AddSingleton<ICreditAdapter, DemoCreditAdapter>();
builder.Services.AddScoped<IPortalPrincipal, PortalPrincipal>();
builder.Services.AddScoped<ICustomers, CustomerService>();
builder.Services.AddScoped<ICustomerConsolidation, CustomerService>();
builder.Services.AddScoped<IProperties, CustomerService>();
builder.Services.AddScoped<ICrmNumberSeries, CustomerService>();
builder.Services.AddScoped<IPropertyReferenceReader, CustomerService>();
builder.Services.AddScoped<CraftOS.Sales.QuotationSubject>();
builder.Services.AddDbContext<BillingDbContext>(options => BillingDbContext.Configure(options, sourceConnection));
builder.Services.AddDbContext<InventoryDbContext>(options => InventoryDbContext.Configure(options, sourceConnection));
builder.Services.AddDbContext<PurchasingDbContext>(options => PurchasingDbContext.Configure(options, sourceConnection));
builder.Services.AddDbContext<SalesDbContext>(options => SalesDbContext.Configure(options, sourceConnection));
builder.Services.AddScoped<CraftOS.Sales.CostEngine>();
builder.Services.AddScoped<ICalculations, CalculationService>();
builder.Services.AddScoped<BillingSources>();
builder.Services.AddScoped<IBilling, InvoiceLedger>();
builder.Services.AddScoped<SupplierArticles>();
builder.Services.AddScoped<ISuppliers, SupplierDirectory>();
builder.Services.AddScoped<StockArticles>();
builder.Services.AddScoped<IWarehouseSources, WarehouseSources>();
builder.Services.AddScoped<StockBook>();
builder.Services.AddScoped<IStockBook>(sp => sp.GetRequiredService<StockBook>());
builder.Services.AddScoped<IMaterialJournal>(sp => sp.GetRequiredService<StockBook>());
builder.Services.AddScoped<IWarehouses>(sp => sp.GetRequiredService<StockBook>());
builder.Services.AddScoped<SupplyPlanner>();
builder.Services.AddScoped<IStockCounts>(sp => sp.GetRequiredService<StockBook>());
builder.Services.AddScoped<IInboundStock>(sp => sp.GetRequiredService<StockBook>());
builder.Services.AddScoped<Receiving>();
builder.Services.AddScoped<IGoodsReceipts, PurchaseOffice>();
builder.Services.AddScoped<ISupplierClaims, PurchaseOffice>();
builder.Services.AddScoped<IReplenishment, PurchaseOffice>();
builder.Services.AddScoped<PurchaseSources>();
builder.Services.AddScoped<IPurchaseOrders, PurchaseOffice>();
builder.Services.AddScoped<IPurchaseMatches, PurchaseOffice>();
builder.Services.AddScoped<IInvoiceMatching, InvoiceMatching>();
builder.Services.AddScoped<ICartIntake, PurchaseOffice>();
builder.Services.AddScoped<IInquiryDirectory, PurchaseOffice>();
builder.Services.AddScoped<IInquirySources, InquirySources>();
builder.Services.AddScoped<IPriceInquiries, InquiryDesk>();
builder.Services.AddHttpClient("wholesale", client =>
{
    client.Timeout = Timeout.InfiniteTimeSpan;
    client.MaxResponseContentBufferSize = 16384;
}).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseCookies = false,
    MaxResponseHeadersLength = 16
});
builder.Services.AddSingleton<CartSessions>();
builder.Services.AddScoped<IIdsConnect, IdsConnect>();
builder.Services.AddScoped<IOrderExchange, PurchaseOffice>();
builder.Services.AddScoped<TradeChannels>();
builder.Services.AddScoped<ITradeDesk, TradeDesk>();
builder.Services.AddHttpClient("trade", client =>
{
    client.Timeout = TimeSpan.FromSeconds(5);
    client.MaxResponseContentBufferSize = 750000;
}).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseCookies = false,
    MaxResponseHeadersLength = 16
});
builder.Services.AddSingleton(new TestSupplierMailbox(builder.Environment.IsDevelopment() &&
    !string.IsNullOrWhiteSpace(builder.Configuration["CRAFTOS_DEV_ACCOUNTS"])));
builder.Services.AddSingleton<IInvoicePrinter, LetterPrinter>();
builder.Services.AddSingleton<IElectronicFiles, ElectronicFiles>();
builder.Services.AddSingleton<IPaymentRenderer, PaymentRenderer>();
builder.Services.AddSingleton(new TestPayments(builder.Environment.IsDevelopment() &&
    !string.IsNullOrWhiteSpace(builder.Configuration["CRAFTOS_DEV_ACCOUNTS"])));
builder.Services.AddSingleton(new TestMailbox(builder.Environment.IsDevelopment() &&
    builder.Configuration["Billing:TestInterruptDelivery"] == "true"));
builder.Services.AddScoped<CraftOS.Sales.QuoteComposer>();
builder.Services.AddScoped<IQuotes, QuoteService>();
builder.Services.AddScoped<IGaebDrafts, GaebDrafts>();
builder.Services.AddScoped<IQuoteApprovals, QuoteService>();
builder.Services.AddScoped<IPortalQuotes, PortalQuoteService>();
builder.Services.AddScoped<IQuotePrincipal, PortalPrincipal>();
builder.Services.AddSingleton<IQuoteSeal, QuoteSeal>();
builder.Services.AddSingleton<IQuotePrinter, LetterPrinter>();
builder.Services.AddScoped<CraftOS.FieldService.VisitSite>();
builder.Services.AddScoped<IReferencePreviews, ReferencePreviews>();
builder.Services.AddScoped<IAccountRegistry, AccountRegistry>();
builder.Services.AddScoped<IUserActor>(services => services.GetRequiredService<RequestActor>());
builder.Services.AddScoped<IUsers, UserService>();
builder.Services.AddScoped<RequestActor>();
builder.Services.AddScoped<ILoginActor>(services => services.GetRequiredService<RequestActor>());
var keyRing = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(connectionFile!))!, "identity-keys");
builder.Services.AddDataProtection().SetApplicationName("CraftOS.Identity").PersistKeysToFileSystem(new DirectoryInfo(keyRing));
builder.Services.AddSingleton(new PasskeySite(builder.Configuration["CRAFTOS_PASSKEY_ORIGIN"], builder.Environment.IsDevelopment()));
builder.Services.AddScoped<FactorProof>();
builder.Services.AddScoped<IFactors, FactorService>();
try
{
    builder.Services.AddSingleton(ExternalProviders.Read(builder.Configuration["CRAFTOS_EXTERNAL_PROVIDERS_FILE"],
        builder.Environment.IsDevelopment()));
}
catch (InvalidOperationException)
{
    Console.Error.WriteLine("CraftOS Host: invalid private external provider configuration.");
    return 1;
}
builder.Services.AddHttpClient("oidc", client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
    client.MaxResponseContentBufferSize = 65536;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddScoped<IExternalSignIn, ExternalSignIn>();
builder.Services.AddScoped<ISignIn, SignInService>();
builder.Services.AddScoped<ISessions, SessionService>();
try
{
    builder.Services.AddSingleton(new OfflinePolicy(builder.Configuration["CRAFTOS_OFFLINE_HOURS"]));
}
catch (FormatException)
{
    Console.Error.WriteLine("CraftOS Host: CRAFTOS_OFFLINE_HOURS must be an integer between 1 and 720.");
    return 1;
}
builder.Services.AddScoped<IOfflineDirectory, OfflineDirectory>();
builder.Services.AddScoped<IOfflineAccess, OfflineAccess>();
builder.Services.AddScoped<IOfflineAttendanceDirectory, OfflineAttendanceDirectory>();
builder.Services.AddScoped<IOfflineAttendanceAccess, OfflineAttendanceAccess>();
builder.Services.AddScoped<IPermissionReader, PermissionReader>();
builder.Services.AddScoped<IRoleAdministration, RoleAdministration>();
builder.Services.AddScoped<IPermissions, PermissionService>();
builder.Services.AddScoped<INetworkPolicy, NetworkPolicyService>();
builder.Services.AddScoped<IIdentityAudit, IdentityAudit>();
builder.Services.AddScoped<IPersonalMembership, TenantService>();
builder.Services.AddScoped<IPrivacyDirectory, PrivacyDirectory>();
builder.Services.AddScoped<IPrivacy, PrivacyService>();
builder.Services.Configure<PasswordHasherOptions>(options => options.IterationCount = 220000);
builder.Services.AddSingleton<PasswordHasher<string>>();
builder.Services.AddRateLimiter(options =>
{
    options.OnRejected = (context, _) =>
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        context.HttpContext.Response.StatusCode = 429;
        return ValueTask.CompletedTask;
    };
    foreach (var name in new[] { "sign-in", "factor-sign-in", "factor-change", "privacy-proof", "privacy-confirm", "directory", "external", "external-return", "external-finish", "ids-return" })
        options.AddPolicy(name, context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddScoped<ITenantActor>(services => services.GetRequiredService<RequestActor>());
builder.Services.AddScoped<ITenantMemberLabels, TenantMemberLabels>();
builder.Services.AddScoped<ITenants, TenantService>();
builder.Services.AddScoped<ITenantAudit, TenantService>();
try
{
    var local = builder.Environment.IsDevelopment() && !string.IsNullOrWhiteSpace(builder.Configuration["CRAFTOS_DEV_ACCOUNTS"]);
    var grants = new CraftOS.Licensing.ModuleEntitlements(builder.Configuration["CRAFTOS_COMPANY_ENTITLEMENTS"], local);
    builder.Services.AddSingleton<ICompanyFeatures>(new CompanyFeatures(grants));
}
catch (FormatException)
{
    Console.Error.WriteLine("CraftOS Host: invalid company module assignments.");
    return 1;
}
builder.Services.AddSingleton<INumberRules, SeriesPolicy>();
builder.Services.AddScoped<ICompanySettings, TenantService>();
builder.Services.AddScoped<IInitialConfiguration, TenantService>();
builder.Services.AddScoped<ISetupWizard, SetupWizard>();
builder.Services.AddSingleton<CompanyExportQueue>();
builder.Services.AddHostedService<CompanyExportWorker>();
builder.Services.AddScoped<IOrganizations, TenantService>();
builder.Services.AddHealthChecks().AddCheck<DatabaseReadiness>("postgresql", HealthStatus.Unhealthy, ["ready"], TimeSpan.FromSeconds(5));
var app = builder.Build();
app.UseRouting();
Monitoring.MapLogging(app);
app.UseExceptionHandler();
app.UseRateLimiter();
app.UseTenantAccess();
if (app.Environment.IsDevelopment())
    app.MapOpenApi().ExcludeFromDescription();
app.MapSystemEndpoints();
app.MapTenantEndpoints();
app.MapUserEndpoints();
app.MapSessionEndpoints();
app.MapOfflineEndpoints();
app.MapFactorEndpoints();
app.MapExternalEndpoints();
app.MapPermissionEndpoints();
app.MapAuditEndpoints();
app.MapCompanySettings();
app.MapSetupWizard();
app.MapCustomers();
app.MapActivities();
app.MapOrderDocuments();
app.MapCatalog();
app.MapCalculations();
app.MapQuotes();
app.MapGaeb();
app.MapBilling();
app.MapEmployees();
app.MapWorkModels();
app.MapScheduling();
app.MapOwnTimesheets();
app.MapMobileAttendance();
app.MapPeriodDeliveries();
app.MapInventory();
app.MapPurchasing();
app.MapIds();
app.MapTrade();
app.MapPricing();
app.MapAssemblies();
app.MapAssemblyNumberSeries();
app.MapDocuments();
app.MapTemplates();
app.MapSearch();
app.MapTransfers();
app.MapProperties();
app.MapPrivacy();
await app.RunAsync();
return 0;

internal sealed class DatabaseReadiness(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<HostDbContext>();
        try
        {
            // Both checks must see the same server and identity, even with pooling.
            return await database.Database.SqlQuery<bool>($"""
                SELECT EXISTS (SELECT 1 FROM pg_catalog.pg_roles AS runtime WHERE rolname = current_user AND current_user = session_user
                    AND rolname = {DatabaseAccess.RuntimeRole} AND rolcanlogin AND NOT rolinherit
                    AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreaterole AND NOT rolcreatedb AND NOT rolreplication
                    AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_auth_members AS membership WHERE membership.member = runtime.oid)
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'craftos_host', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'tenancy', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'identity', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'crm', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'catalog', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'documents', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'assets', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'projects', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'sales', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'billing', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'inventory', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'personnel', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'scheduling', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'time_tracking', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'payroll', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'purchasing', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'communication', 'CREATE')
                    AND NOT pg_catalog.has_schema_privilege(current_user, 'portal', 'CREATE')
                    AND tenancy.runtime_grants_ok()
                    AND identity.runtime_grants_ok()
                    AND crm.runtime_grants_ok()
                    AND catalog.runtime_grants_ok()
                    AND catalog.pricing_grants_ok()
                    AND catalog.assemblies_grants_ok()
                    AND catalog.assembly_number_ledger_ok()
                    AND documents.runtime_grants_ok()
                    AND documents.storage_grants_ok()
                    AND documents.versions_grants_ok()
                    AND documents.template_grants_ok()
                    AND documents.search_grants_ok()
                    AND tenancy.publication_grants_ok()
                    AND assets.runtime_grants_ok()
                    AND projects.runtime_grants_ok()
                    AND projects.directory_grants_ok()
                    AND projects.order_origin_grants_ok()
                    AND projects.order_contract_grants_ok()
                    AND billing.account_grants_ok()
                    AND personnel.directory_grants_ok()
                    AND personnel.qualification_grants_ok()
                    AND personnel.qualification_directory_grants_ok()
                    AND personnel.absence_grants_ok()
                    AND personnel.work_model_grants_ok()
                    AND personnel.warning_rules_ok()
                    AND personnel.transfer_workplace_head_grants_ok()
                    AND scheduling.calendar_grants_ok()
                    AND scheduling.resources_grants_ok()
                    AND pg_catalog.to_regclass('scheduling.mobile_dispatch_head') IS NOT NULL
                    AND scheduling.mobile_orders_grants_ok()
                    AND time_tracking.own_grants_ok()
                    AND time_tracking.allocation_grants_ok()
                    AND time_tracking.correction_grants_ok()
                    AND time_tracking.correction_withdrawal_grants_ok()
                    AND time_tracking.period_grants_ok()
                    AND pg_catalog.to_regclass('time_tracking.period_upgrade') IS NULL
                    AND time_tracking.period_handoff_grants_ok()
                    AND time_tracking.period_transfer_metadata_grants_ok()
                    AND time_tracking.period_transfer_vote_journal_structure_ok()
                    AND time_tracking.period_transfer_vote_journal_grants_ok()
                    AND payroll.period_receipt_grants_ok()
                    AND projects.period_receipt_grants_ok()
                    AND time_tracking.stamp_grants_ok()
                    AND time_tracking.mobile_attendance_grants_ok()
                    AND time_tracking.withdrawal_grants_ok()
                    AND time_tracking.warning_grants_ok()
                    AND inventory.stock_grants_ok()
                    AND inventory.warehouse_grants_ok()
                    AND inventory.journal_grants_ok()
                    AND inventory.count_grants_ok()
                    AND purchasing.goods_grants_ok()
                    AND purchasing.claim_grants_ok()
                    AND purchasing.match_grants_ok()
                    AND sales.calculation_grants_ok()
                    AND sales.quote_grants_ok()
                    AND sales.quote_history_grants_ok()
                    AND sales.quote_approval_grants_ok()
                    AND sales.gaeb_grants_ok()
                    AND communication.task_grants_ok()
                    AND portal.runtime_grants_ok()
                    AND portal.confirmation_grants_ok()
                    AND crm.address_grants_ok()
                    AND crm.property_grants_ok()
                    AND crm.activity_grants_ok()
                    AND crm.history_grants_ok()
                    AND crm.consolidation_grants_ok()
                    AND crm.number_series_grants_ok()
                    AND identity.access_grants_ok()
                    AND identity.permission_grants_ok()
                    AND identity.factor_grants_ok()
                    AND identity.audit_grants_ok()
                    AND identity.privacy_grants_ok()
                    AND identity.offline_grants_ok()
                    AND identity.personal_session_generation_grants_ok()
                    AND identity.period_transfer_vote_proof_grants_ok()
                    AND tenancy.audit_grants_ok()
                    AND tenancy.settings_grants_ok()
                    AND tenancy.setup_grants_ok()
                    AND EXISTS (SELECT 1 FROM identity.network_policy WHERE id = 1)
                    AND tenancy.organization_grants_ok()
                    AND tenancy.unit_grants_ok()
                    AND NOT pg_catalog.has_table_privilege(current_user, 'tenancy.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'identity.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'crm.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'catalog.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'documents.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'assets.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'projects.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'sales.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'billing.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'inventory.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'personnel.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'scheduling.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'time_tracking.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'payroll.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'purchasing.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'communication.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'portal.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'tenancy.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'identity.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'crm.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'catalog.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'documents.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'assets.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'projects.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'sales.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'billing.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'inventory.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'personnel.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'scheduling.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'time_tracking.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'payroll.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'purchasing.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'communication.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'portal.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES')
                    AND (SELECT count(*) FROM pg_catalog.pg_class WHERE relnamespace = 'tenancy'::regnamespace
                        AND relname IN ('tenant','membership','audit','outbox') AND relrowsecurity AND relforcerowsecurity
                        AND relowner = 'craftos_tenancy_owner'::regrole) = 4
                    AND NOT pg_catalog.has_database_privilege(current_user, current_database(), 'CREATE,TEMP')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'craftos_host.capability', 'INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,SELECT WITH GRANT OPTION')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'craftos_host.capability', 'INSERT,UPDATE,REFERENCES,SELECT WITH GRANT OPTION')
                    AND NOT pg_catalog.has_table_privilege(current_user, 'craftos_host.__ef_migrations_history', 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT pg_catalog.has_any_column_privilege(current_user, 'craftos_host.__ef_migrations_history', 'SELECT,INSERT,UPDATE,REFERENCES'))
                AND EXISTS (SELECT 1 FROM craftos_host.capability
                    WHERE key = {HostDbContext.FoundationKey} AND version = {HostDbContext.FoundationVersion}) AS "Value"
                """).SingleAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy();
        }
        catch (Exception error) when (error is NpgsqlException or TimeoutException or OperationCanceledException or
            InvalidOperationException { InnerException: NpgsqlException or TimeoutException or OperationCanceledException })
        {
            // No provider exception, server details or credentials in the public health response.
            return HealthCheckResult.Unhealthy();
        }
    }
}
