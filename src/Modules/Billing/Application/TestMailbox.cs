namespace CraftOS.Billing;

// Local test channel only. With the optional development fault, the first request fails before acceptance,
// the second stores the file but loses the acknowledgement, and a retry recovers the original receipt.
public sealed class TestMailbox(bool interruptDelivery = false)
{
    public string Outcome(bool routeMatches, bool received, int attempts)
    {
        if (received) return "received";
        if (!routeMatches) return "route_changed";
        if (interruptDelivery && attempts == 0) return "unavailable";
        return interruptDelivery ? "receipt_pending" : "received";
    }
}
