namespace CraftOS.CRM.Contracts.V1;

public sealed record ActivityRights(
    bool ReadHistory, bool ReadOrders, bool EditOrders, bool ReadMessages, bool EditMessages,
    bool ReadTenantMessages, bool EditTenantMessages,
    bool ReadNotes, bool EditNotes, bool ReadPrices, bool EditPrices, bool ReadPipeline, bool EditPipeline,
    bool CheckCredit, bool ReadFeedback, bool EditFeedback, bool ShareCase,
    bool ReadProjects, bool EditProjects, bool ReadOrderBasis,
    bool ManageOrderNumbers, bool ConfirmOrders, bool SendOrderConfirmations,
    bool ReadProjectTime, bool ReadProjectCosts, bool MaintainProjectValues, bool AuthorizeProjectValues,
    bool ManageContractors, bool CloseProjects, bool ManageDeadlines, bool ReviewDeadlines,
    bool ReadInternalTasks, bool EditInternalTasks,
    bool ReadContracts, bool EditContracts, bool SendContracts, bool ReadSecurities,
    bool ManageSecurities, bool ReadDeeds, bool ReleaseSecurities, bool PaySecurities,
    bool ReadInspections, bool RecordInspections, bool ReadInspectionProof, bool ManageDefects,
    bool ReportRepairs, bool VerifyRepairs, bool ManageWarranty, bool ReadProjectPhotos);
public sealed record CustomerCompany(Guid Id, string Name);

// The directory returns only scoped summaries for the requested page. The individual link contains no customer fields.
public interface ICustomerLink
{
    Task<T> WithDirectory<T>(Guid tenantId, Func<CustomerScope, Func<Guid[], Task<CustomerSummary[]>>, Task<T>> action,
        CancellationToken ct);
    Task<T> WithCustomer<T>(Guid tenantId, Guid customerId, bool requireActive,
        Func<CustomerScope, Task<T>> action, CancellationToken ct);
}

public sealed record ActivityEntry(DateTime At, Guid Id, long Revision, string Kind, string Title, Guid? CompanyId);
public sealed record CustomerActivity(ActivityRights Rights, CustomerCompany[] Companies, ActivityEntry[] Events, long Total);

public interface ICustomerHistory
{
    Task<CustomerActivity> Changes(Guid tenantId, Guid customerId, DateTime? before, Guid? beforeId, long? beforeRevision,
        CancellationToken ct);
}
