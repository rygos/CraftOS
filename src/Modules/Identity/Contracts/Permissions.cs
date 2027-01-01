namespace CraftOS.Identity.Contracts.V1;

public static class PermissionNames
{
    public const string ReadStaff = "personnel.staff.read";
    public const string EditStaff = "personnel.staff.edit";
    public const string LinkStaffAccounts = "personnel.accounts.assign";
    public const string ReadWorkModels = "personnel.workmodels.read";
    public const string EditWorkModels = "personnel.workmodels.edit";
    public const string ReadAbsences = "personnel.absences.read";
    public const string EditAbsences = "personnel.absences.edit";
    public const string ReadQualifications = "personnel.qualifications.read";
    public const string EditQualifications = "personnel.qualifications.edit";
    public const string ManageQualifications = "personnel.qualifications.manage";
    public const string SelectQualification = "scheduling.qualifications.select";
    public const string ReadOwnTimes = "timetracking.self.read";
    public const string EvaluateOwnDay = "timetracking.self.evaluate";
    public const string ReadWorkWarnings = "timetracking.warnings.read";
    public const string AcknowledgeWorkWarnings = "timetracking.warnings.acknowledge";
    public const string RecordOwnTimes = "timetracking.self.write";
    public const string AllocateOwnTimes = "timetracking.self.allocate";
    public const string SetBillability = "timetracking.billability.set";
    public const string CorrectOwnTimes = "timetracking.self.correct";
    public const string ReadTimeCorrections = "timetracking.corrections.read";
    public const string DecideTimeCorrections = "timetracking.corrections.decide";
    public const string SubmitOwnPeriod = "timetracking.self.submit";
    public const string ReadPeriods = "timetracking.periods.read";
    public const string DecidePeriods = "timetracking.periods.decide";
    public const string VotePayrollOriginal = "timetracking.transfer.payroll.original.vote";
    public const string VotePayrollNew = "timetracking.transfer.payroll.new.vote";
    public const string VoteProjectsOriginal = "timetracking.transfer.projects.original.vote";
    public const string VoteProjectsNew = "timetracking.transfer.projects.new.vote";
    public const string ReceivePayrollPeriods = "payroll.periods.receive";
    public const string ReceiveProjectPeriods = "projects.periods.receive";
    public const string ReadCompanyCalendar = "scheduling.company.read";
    public const string EditCompanyCalendar = "scheduling.company.edit";
    public const string ReadPersonalCalendar = "scheduling.personal.read";
    public const string EditPersonalCalendar = "scheduling.personal.edit";
    public const string ReadDispatch = "scheduling.dispatch.read";
    public const string EditDispatch = "scheduling.dispatch.edit";
    public const string NotifyAppointments = "scheduling.notify";
    public const string DispatchAllBranches = "scheduling.dispatch.central";
    public const string ReadResourcePlan = "scheduling.resources.read";
    public const string BookResources = "scheduling.resources.book";
    public const string ReadMobileOrders = "scheduling.mobile.read";
    public const string AssignMobileOrders = "scheduling.mobile.assign";
    public const string PublishChecklists = "fieldservice.checklists.publish";
    public const string ManageResources = "scheduling.resources.manage";
    public const string RenameTenant = "tenant.rename";
    public const string EditGroups = "groups.edit";
    public const string ReadCustomers = "crm.customers.read";
    public const string EditCustomers = "crm.customers.edit";
    public const string ReadContacts = "crm.contacts.read";
    public const string EditContacts = "crm.contacts.edit";
    public const string ReadAddresses = "crm.addresses.read";
    public const string EditAddresses = "crm.addresses.edit";
    public const string ReadProperties = "crm.properties.read";
    public const string EditProperties = "crm.properties.edit";
    public const string ReadRelations = "crm.relations.read";
    public const string EditRelations = "crm.relations.edit";
    public const string ReadHistory = "crm.history.read";
    public const string ReadOrders = "projects.orders.read";
    public const string EditOrders = "projects.orders.edit";
    public const string ReadMessages = "communication.messages.read";
    public const string EditMessages = "communication.messages.edit";
    public const string ReadTenantMessages = "communication.tenant.read";
    public const string EditTenantMessages = "communication.tenant.edit";
    public const string ReadNotes = "crm.notes.read";
    public const string EditNotes = "crm.notes.edit";
    public const string ReadPrices = "crm.prices.read";
    public const string EditPrices = "crm.prices.edit";
    public const string ReadPipeline = "crm.pipeline.read";
    public const string EditPipeline = "crm.pipeline.edit";
    public const string CheckCredit = "crm.credit.check";
    public const string ReadFeedback = "crm.feedback.read";
    public const string EditFeedback = "crm.feedback.edit";
    public const string ShareCase = "portal.cases.share";
    public const string ReadCatalog = "catalog.products.read";
    public const string EditCatalog = "catalog.products.edit";
    public const string ReadCosts = "sales.costs.read";
    public const string CalculateCosts = "sales.costs.calculate";
    public const string ConfigureCosts = "sales.costs.configure";
    public const string ReadEstimates = "sales.estimates.read";
    public const string ReadQuotes = "sales.quotes.read";
    public const string ReadGaeb = "sales.gaeb.read";
    public const string ImportGaeb = "sales.gaeb.import";
    public const string ExportGaeb = "sales.gaeb.export";
    public const string ComposeQuotes = "sales.quotes.compose";
    public const string PrintQuotes = "sales.quotes.print";
    public const string ReleaseQuotes = "sales.quotes.release";
    public const string ReadQuoteProof = "sales.quotes.proof";
    public const string ReadAssemblies = "catalog.assemblies.read";
    public const string EditAssemblies = "catalog.assemblies.edit";
    public const string EditLabor = "catalog.installation.edit";
    public const string ReadSalesPrices = "catalog.sale.read";
    public const string EditSalesPrices = "catalog.sale.edit";
    public const string ReadPurchasePrices = "catalog.purchase.read";
    public const string EditPurchasePrices = "catalog.purchase.edit";
    public const string ImportPurchasePrices = "catalog.purchase.import";
    public const string ApproveSubstitute = "catalog.substitutes.approve";
    public const string ReadCatalogMedia = "documents.catalog.read";
    public const string EditCatalogMedia = "documents.catalog.edit";
    public const string ManageOrderNumbers = "projects.orders.configure";
    public const string ConfirmOrders = "projects.orders.confirm";
    public const string SendOrderConfirmations = "projects.orders.send";
    public const string ReadProjectTime = "projects.time.read";
    public const string ReadProjectCosts = "projects.costs.read";
    public const string MaintainProjectValues = "projects.values.edit";
    public const string AuthorizeProjectValues = "projects.values.approve";
    public const string ManageContractors = "projects.external.edit";
    public const string ManageDeadlines = "projects.deadlines.edit";
    public const string ReadInspections = "projects.inspections.read";
    public const string RecordInspections = "projects.inspections.record";
    public const string ReadInspectionProof = "projects.inspections.proof";
    public const string ManageDefects = "projects.defects.manage";
    public const string ReportRepairs = "projects.defects.report";
    public const string VerifyRepairs = "projects.defects.verify";
    public const string ManageWarranty = "projects.warranty.manage";
    public const string ReviewDeadlines = "projects.deadlines.approve";
    public const string ReadStock = "inventory.stock.read";
    public const string EditStockLevels = "inventory.levels.edit";
    public const string PostStock = "inventory.stock.post";
    public const string ManageWarehouses = "inventory.warehouses.manage";
    public const string MarkHazards = "inventory.hazards.edit";
    public const string ApproveSafety = "inventory.safety.approve";
    public const string PermitStorage = "inventory.places.release";
    public const string ReadValuation = "inventory.valuation.read";
    public const string EditValuation = "inventory.valuation.edit";
    public const string CorrectStock = "inventory.stock.correct";
    public const string ReadCounts = "inventory.counts.read";
    public const string RecordCounts = "inventory.counts.record";
    public const string ApproveCounts = "inventory.counts.approve";
    public const string ReserveStock = "inventory.stock.reserve";
    public const string PostConsignment = "inventory.consignment.post";
    public const string ReadSuppliers = "purchasing.suppliers.read";
    public const string EditSuppliers = "purchasing.suppliers.edit";
    public const string RateSuppliers = "purchasing.reviews.edit";
    public const string ReadSupplierAgreements = "purchasing.agreements.read";
    public const string EditSupplierAgreements = "purchasing.agreements.edit";
    public const string ReadPurchases = "purchasing.orders.read";
    public const string EditPurchases = "purchasing.orders.edit";
    public const string ReleasePlans = "purchasing.plans.release";
    public const string EditPurchaseLimits = "purchasing.limits.edit";
    public const string ApprovePurchases = "purchasing.orders.approve";
    public const string UnlimitedPurchases = "purchasing.orders.unlimited";
    public const string SendPurchases = "purchasing.orders.send";
    public const string TestPurchaseReplies = "purchasing.orders.test";
    public const string ReadGoods = "purchasing.receipts.read";
    public const string ReceiveGoods = "purchasing.receipts.receive";
    public const string InspectGoods = "purchasing.receipts.inspect";
    public const string ReadClaims = "purchasing.claims.read";
    public const string EditClaims = "purchasing.claims.edit";
    public const string ReturnGoods = "purchasing.claims.return";
    public const string RecordSupplierCredit = "purchasing.claims.credit";
    public const string ApproveSupplierCredit = "purchasing.claims.approve";
    public const string ReadInvoices = "billing.invoices.read";
    public const string ConfigureInvoices = "billing.rules.manage";
    public const string VerifyRecipients = "billing.recipients.verify";
    public const string PrepareInvoices = "billing.invoices.edit";
    public const string ApproveInvoices = "billing.invoices.approve";
    public const string ManagePayments = "billing.payments.manage";
    public const string ConnectPayments = "billing.payments.connect";
    public const string ManageReminders = "billing.reminders.manage";
    public const string SendReminders = "billing.reminders.send";
    public const string SimulatePayments = "billing.payments.simulate";
    public const string CorrectInvoices = "billing.invoices.correct";
    public const string IssueInvoices = "billing.invoices.issue";
    public const string ManagePlans = "billing.plans.manage";
    public const string ProcessPlans = "billing.plans.run";
    public const string PublishTaxRules = "billing.tax.publish";
    public const string AssessInvoiceTax = "billing.tax.assess";
    public const string RecordInvoicePayments = "billing.payments.record";
    public const string CreateElectronicFormat = "billing.formats.create";
    public const string ReadIncomingInvoices = "billing.incoming.read";
    public const string ReceiveInvoices = "billing.incoming.receive";
    public const string DownloadIncomingInvoices = "billing.incoming.original";
    public const string TransferIncomingInvoices = "billing.incoming.transfer";
    public const string ReadPurchaseReferences = "billing.purchases.read";
    public const string SendInvoices = "billing.invoices.send";
    public const string ReadContracts = "projects.contracts.read";
    public const string EditContracts = "projects.contracts.edit";
    public const string SendContracts = "projects.contracts.send";
    public const string ReadSecurities = "projects.securities.read";
    public const string ManageSecurities = "projects.securities.edit";
    public const string ReadDeeds = "projects.securities.deeds";
    public const string ReleaseSecurities = "projects.securities.release";
    public const string PaySecurities = "projects.securities.payout";
    public const string ReadInternalTasks = "communication.tasks.read";
    public const string EditInternalTasks = "communication.tasks.edit";
    public const string CloseProjects = "projects.close";
    public const string ReadProjects = "projects.directory.read";
    public const string EditProjects = "projects.directory.edit";
    public const string ReadDocuments = "documents.files.read";
    public const string EditDocuments = "documents.files.edit";
    public const string ClassifyDocuments = "documents.classify";
    public const string TeamDocuments = "documents.team.read";
    public const string ReadTemplates = "documents.templates.read";
    public const string PrintTemplates = "documents.templates.print";
    public const string ReadRestrictedFields = "documents.templates.fields";
    public const string ReadAssets = "assets.components.read";
    public const string EditAssets = "assets.components.edit";

    public static bool DirectTransferVote(string? value) => value is
        VotePayrollOriginal or VotePayrollNew or VoteProjectsOriginal or VoteProjectsNew;

    public static bool PersonalOnly(string? value) => DirectTransferVote(value) || value == PublishChecklists;

    public static bool Known(string? value) => PersonalOnly(value) || value is RenameTenant or EditGroups
        or ReadStaff or EditStaff or LinkStaffAccounts or ReadAbsences or EditAbsences
        or ReadWorkModels or EditWorkModels or EvaluateOwnDay
        or ReadWorkWarnings or AcknowledgeWorkWarnings
        or ReadQualifications or EditQualifications or ManageQualifications or SelectQualification
        or ReadOwnTimes or RecordOwnTimes or AllocateOwnTimes or SetBillability
        or CorrectOwnTimes or ReadTimeCorrections or DecideTimeCorrections
        or SubmitOwnPeriod or ReadPeriods or DecidePeriods or ReceivePayrollPeriods or ReceiveProjectPeriods
        or ReadCompanyCalendar or EditCompanyCalendar or ReadPersonalCalendar or EditPersonalCalendar or ReadDispatch or EditDispatch or NotifyAppointments
        or DispatchAllBranches
        or ReadResourcePlan or BookResources or ManageResources or ReadMobileOrders or AssignMobileOrders
        or ReadCustomers or EditCustomers or ReadContacts or EditContacts or ReadAddresses or EditAddresses
        or ReadProperties or EditProperties or ReadRelations or EditRelations
        or ReadHistory or ReadOrders or EditOrders or ReadMessages or EditMessages
        or ReadTenantMessages or EditTenantMessages
        or ReadNotes or EditNotes or ReadPrices or EditPrices
        or ReadPipeline or EditPipeline or CheckCredit
        or ReadFeedback or EditFeedback or ShareCase
        or ReadCatalog or EditCatalog or ApproveSubstitute
        or ReadAssemblies or EditAssemblies or EditLabor
        or ReadCosts or CalculateCosts or ConfigureCosts or ReadEstimates
        or ReadGaeb or ImportGaeb or ExportGaeb
        or ReadQuotes or ComposeQuotes or PrintQuotes or ReleaseQuotes or ReadQuoteProof
        or ReadProjects or EditProjects or ManageOrderNumbers or ConfirmOrders or SendOrderConfirmations
        or ReadProjectTime or ReadProjectCosts or MaintainProjectValues or AuthorizeProjectValues
        or ManageContractors or CloseProjects
        or ReadStock or EditStockLevels or PostStock
        or ReadValuation or EditValuation or CorrectStock or ReserveStock
        or ReadCounts or RecordCounts or ApproveCounts
        or ManageWarehouses or MarkHazards or ApproveSafety or PermitStorage or PostConsignment
        or ReadSuppliers or EditSuppliers or RateSuppliers or ReadSupplierAgreements or EditSupplierAgreements
        or ReadPurchases or EditPurchases or ReleasePlans or EditPurchaseLimits
        or ApprovePurchases or UnlimitedPurchases or SendPurchases or TestPurchaseReplies
        or ReadGoods or ReceiveGoods or InspectGoods
        or ReadClaims or EditClaims or ReturnGoods or RecordSupplierCredit or ApproveSupplierCredit
        or ReadInvoices or ConfigureInvoices or VerifyRecipients or PrepareInvoices or ApproveInvoices
        or ManagePayments or ConnectPayments or ManageReminders or SendReminders or SimulatePayments
        or IssueInvoices or CorrectInvoices or ManagePlans or ProcessPlans or SendInvoices or RecordInvoicePayments
        or PublishTaxRules or AssessInvoiceTax
        or CreateElectronicFormat or ReadIncomingInvoices or ReceiveInvoices
        or DownloadIncomingInvoices or TransferIncomingInvoices or ReadPurchaseReferences
        or ReadContracts or EditContracts or SendContracts or ReadSecurities or ManageSecurities
        or ReadDeeds or ReleaseSecurities or PaySecurities
        or ReadInspections or RecordInspections or ReadInspectionProof or ManageDefects
        or ReportRepairs or VerifyRepairs or ManageWarranty
        or ManageDeadlines or ReviewDeadlines or ReadInternalTasks or EditInternalTasks
        or ReadDocuments or EditDocuments or ClassifyDocuments or TeamDocuments
        or ReadTemplates or PrintTemplates or ReadRestrictedFields
        or ReadSalesPrices or EditSalesPrices or ReadPurchasePrices or EditPurchasePrices or ImportPurchasePrices
        or ReadCatalogMedia or EditCatalogMedia or ReadAssets or EditAssets;
}

public sealed record RoleView(Guid Id, string Name, string[] Permissions);
public sealed record MemberRights(Guid UserId, Guid MembershipId, Guid[] RoleIds, string[] Allow, string[] Deny, string[] Effective);
public sealed record PermissionView(long Revision, RoleView[] Roles, MemberRights[] Members);
public sealed record NetworkView(long Revision, string[] Allow, string[] Deny);

public interface IPermissionReader
{
    Task<string[]> Effective(Guid userId, Guid tenantId, Guid membershipId, CancellationToken ct);
}

// The host keeps the verified tenant and its membership bindings stable throughout the operation.
public interface IRoleAdministration
{
    Task<T> WithDirectory<T>(Guid tenantId, Func<IReadOnlyDictionary<Guid, Guid>, Task<T>> action, CancellationToken ct);
}

public interface IPermissions
{
    Task<PermissionView> Read(Guid tenantId, CancellationToken ct);
    Task<PermissionView> SaveRole(Guid tenantId, long revision, Guid? id, string? name, string[]? permissions, CancellationToken ct);
    Task<PermissionView> Assign(Guid tenantId, long revision, Guid userId, Guid membershipId,
        Guid[]? roleIds, string[]? allow, string[]? deny, CancellationToken ct);
}

public interface INetworkPolicy
{
    Task<bool> Admits(string? peer, CancellationToken ct);
    Task<NetworkView> Read(CancellationToken ct);
    Task<NetworkView> Save(string? peer, long revision, string[]? allow, string[]? deny, CancellationToken ct);
}
