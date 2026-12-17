namespace CraftOS.CRM.Contracts.V1;

public sealed record ActivityRights(
    bool ReadHistory, bool ReadOrders, bool EditOrders, bool ReadMessages, bool EditMessages,
    bool ReadTenantMessages, bool EditTenantMessages,
    bool ReadNotes, bool EditNotes, bool ReadPrices, bool EditPrices, bool ReadPipeline, bool EditPipeline,
    bool CheckCredit, bool ReadFeedback, bool EditFeedback, bool ShareCase,
    bool ReadProjects, bool EditProjects, bool ReadOrderBasis);
public sealed record CustomerCompany(Guid Id, string Name);

// A verified customer reference for a source module. No customer fields or contacts leave the module.
public interface ICustomerLink
{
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
