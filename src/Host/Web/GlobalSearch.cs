using CraftOS.Api;
using CraftOS.Context;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Documents.Contracts.V1;
using CraftOS.Identity.Contracts.V1;

namespace CraftOS.Host;

internal sealed class GlobalSearch(ITenantGate gate, ICustomers customers, IDocuments documents) : IGlobalSearch
{
    private const int PageSize = 20;
    private static readonly string[] ReadPermissions =
    [
        PermissionNames.ReadCustomers, PermissionNames.ReadContacts, PermissionNames.ReadDocuments,
        PermissionNames.TeamDocuments, PermissionNames.ReadProjects, PermissionNames.ReadProperties,
        PermissionNames.ReadAssets, PermissionNames.ReadCatalog
    ];

    private Task<ModuleActor> Actor(Guid tenant, CancellationToken ct) =>
        gate.WithActor(tenant, Task.FromResult, ct);

    public async Task<SearchResults> Find(Guid tenantId, SearchInput input, CancellationToken ct)
    {
        if (input.Query is not { Length: >= 1 and <= 120 } query || query.Any(char.IsControl) ||
            !query.Any(char.IsLetterOrDigit) || input.Scope is not (null or "all" or "customers" or "documents") ||
            input.Offset < 0) throw ModuleException.Invalid();
        var terms = query.Trim().Normalize();
        var actor = await Actor(tenantId, ct);
        var hits = new List<SearchHit>();
        var clients = 0;
        var files = 0;
        if (actor.Can(PermissionNames.ReadCustomers))
        {
            if (input.Scope != "documents")
            {
                var page = await customers.Directory(tenantId, terms, input.Offset, PageSize, ct);
                clients = page.Total;
                hits.AddRange(page.Items.Select(c => new SearchHit("customers", c.Id, c.Name,
                    c.Contact == null ? "customer" : "contact", c.Contact ?? c.Number, null)));
            }
            if (input.Scope != "customers" && actor.Can(PermissionNames.ReadDocuments))
            {
                var page = await documents.Search(tenantId, terms, Math.Max(0, input.Offset - clients),
                    PageSize - hits.Count, ct);
                files = page.Total;
                hits.AddRange(page.Items.Select(d =>
                    new SearchHit("documents", d.Id, d.Title, d.Source, d.Excerpt, d.Version)));
            }
        }
        var current = await Actor(tenantId, ct);
        if (current.UserId != actor.UserId || current.MembershipId != actor.MembershipId ||
            ReadPermissions.Any(p => current.Can(p) != actor.Can(p))) throw ModuleException.Conflict();
        var next = (long)input.Offset + hits.Count;
        return new(clients, files, hits.ToArray(), next < (long)clients + files && next <= int.MaxValue ? (int)next : null);
    }
}
