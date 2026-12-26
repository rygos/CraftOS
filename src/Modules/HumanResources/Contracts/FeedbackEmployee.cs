using System.Runtime.CompilerServices;

// Only this small contract assembly is shared. EmployeeDirectory's internal
// model, queries and context are not opened to the composition root.
[assembly: InternalsVisibleTo("CraftOS.HumanResources")]
[assembly: InternalsVisibleTo("CraftOS.Host")]

namespace CraftOS.HumanResources.Contracts.V1;

// Already inside the authorized feedback operation. No selection of an employee,
// no roster or employment details and no detached positive result.
internal interface IFeedbackEmployee
{
    Task WithCurrentFeedbackEmployee(Guid tenant, Guid company, Guid user, Guid membership,
        Func<Guid, Task> complete, CancellationToken ct);
}
