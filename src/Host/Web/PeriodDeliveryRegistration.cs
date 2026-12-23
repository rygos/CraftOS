using Microsoft.AspNetCore.RateLimiting;
using CraftOS.CRM;
using CraftOS.CRM.Contracts.V1;
using CraftOS.HumanResources;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Payroll;
using CraftOS.Payroll.Contracts.V1;
using CraftOS.Projects;
using CraftOS.Projects.Contracts.V1;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;

namespace CraftOS.Host;

internal static class PeriodDeliveryRegistration
{
    internal static void AddPeriodDeliveries(this IServiceCollection services, string connection)
    {
        // A payroll pull can hold TimeTracking, Payroll and HR connections
        // concurrently. Keep headroom in the shared 19-connection source pool.
        services.AddRateLimiter(options => options.AddConcurrencyLimiter("period-delivery", policy =>
        {
            policy.PermitLimit = 4;
            policy.QueueLimit = 0;
        }));
        services.AddDbContext<PayrollDbContext>(options => PayrollDbContext.Configure(options, connection));
        services.AddScoped<IPeriodWorkplace, EmployeeDirectory>();
        services.AddScoped<IActiveProjectSites, CustomerService>();
        services.AddScoped<PeriodDeliveryScope>();
        services.AddScoped<IPeriodDeliveryScope>(p => p.GetRequiredService<PeriodDeliveryScope>());
        services.AddScoped<IPayrollPeriodScope>(p => p.GetRequiredService<PeriodDeliveryScope>());
        services.AddScoped<IProjectPeriodScope>(p => p.GetRequiredService<PeriodDeliveryScope>());
        services.AddScoped<IPayrollPeriods, PayrollPeriods>();
        services.AddScoped<IProjectPeriods, ProjectPeriods>();
        services.AddScoped<IPeriodRecipients, PeriodRecipients>();
        services.AddScoped<IPeriodDeliveries, PeriodDeliveries>();
    }
}
