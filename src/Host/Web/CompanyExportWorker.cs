using CraftOS.Tenancy;

namespace CraftOS.Host;

internal sealed class CompanyExportWorker(CompanyExportQueue exports) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => exports.Run(stoppingToken);
}
