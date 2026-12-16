using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CraftOS.Host.Persistence;

// Model generation does not open a database connection. Applying migrations uses
// the separate CraftOS migrator and its role; this factory supplies no credentials.
public sealed class HostDesignTimeFactory : IDesignTimeDbContextFactory<HostDbContext>
{
    public HostDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<HostDbContext>();
        HostDbContext.Configure(options, "");
        return new HostDbContext(options.Options);
    }
}
