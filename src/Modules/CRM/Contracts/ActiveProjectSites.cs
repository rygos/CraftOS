namespace CraftOS.CRM.Contracts.V1;

// One protected check for all the project sites in a single incoming document.
// No directory or identification of which site failed is returned to the caller.
public interface IActiveProjectSites
{
    Task<T> WithSites<T>(Guid tenant, Guid company,
        Func<CustomerScope, Func<Guid, Guid[], Task>, Task<T>> action, CancellationToken ct);
}
