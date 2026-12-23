namespace CraftOS.CRM.Contracts.V1;

public sealed record ClientRecord(int Line, string Reference, string Number, string Kind, string Name,
    string ContactReference, string Contact, string Email, string Phone);
public sealed record ClientExport(ClientRecord[] Records, Guid? Next);
public sealed record ClientIssue(int Line, string Code);
public sealed record ClientImport(int Created, int Matched, int NewPeople, int KnownPeople, int Links,
    int ExistingLinks, ClientIssue[] Issues, ClientNumberContinuation? NumberContinuation = null);

public interface ICustomerTransfers
{
    Task<ClientExport> ExportClients(Guid tenantId, Guid? after, CancellationToken ct);
    Task<ClientImport> ImportClients(Guid tenantId, string origin, ClientRecord[] rows,
        Func<ClientImport, bool> approve, CancellationToken ct);
}
