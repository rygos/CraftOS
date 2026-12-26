using System.Runtime.CompilerServices;

// Friends of the contract assembly only. No access to Identity persistence internals.
[assembly: InternalsVisibleTo("CraftOS.Identity")]
[assembly: InternalsVisibleTo("CraftOS.Host")]

namespace CraftOS.Identity.Contracts.V1;

// Internal continuation for the staff operation only. The session generation
// belongs to Identity and the final check expires with the held transaction.
internal interface IFeedbackSession
{
    Task WithFeedbackSession(Guid expectedUser, Func<Func<CancellationToken, Task>, Task> complete,
        CancellationToken ct);
}
