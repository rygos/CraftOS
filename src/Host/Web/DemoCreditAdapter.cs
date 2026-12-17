using CraftOS.CRM.Contracts.V1;

namespace CraftOS.Host;

// This adapter is local and can only acknowledge a fixed synthetic test case.
internal sealed class DemoCreditAdapter(IHostEnvironment host, IConfiguration config) : ICreditAdapter
{
    public bool Available => host.IsDevelopment() && config["CRAFTOS_DEMO_CREDIT"] == "synthetic-v1";

    public Task<CheckReceipt> Send(TestQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!Available) throw new CustomerException(CustomerError.Forbidden);
        if (query.Reference == "DEMO-OFFLINE") throw new CustomerException(CustomerError.Unavailable);
        if (query.Reference != "DEMO-OK") throw new CustomerException(CustomerError.Invalid);
        return Task.FromResult(new CheckReceipt("test-received", ["reference"]));
    }
}
