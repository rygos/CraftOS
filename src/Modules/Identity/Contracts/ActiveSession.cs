namespace CraftOS.Identity.Contracts.V1;

// Revalidate the authenticated session after waiting for application locks.
public interface IActiveSession
{
    Task Check(CancellationToken ct);
}
