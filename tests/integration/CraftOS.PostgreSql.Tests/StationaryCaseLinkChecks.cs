using CraftOS.Context;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static partial class PendingStampChecks
{
    // Test-only contract probe. These are explicit, independently authorized
    // case bindings for this operation, never a list of open or recent cases.
    // No mobile session or binding is obtained from a card or a terminal.
    private sealed record MobileBinding(Guid CaseId, OnlineStampAuthority Owner);

    private sealed class BoundReader(SimulatedStampReader reader, MobileBinding issued) : IStationaryEndVerifier
    {
        internal OnlineStampAuthority? Current;
        internal MobileBinding[] Links = [];

        private StationaryEndProof? Match(StationaryEndProof? proof)
        {
            if (proof is null || Current is not { } active || Links is not [{ } link] ||
                link != issued || link.CaseId == Guid.Empty || link.CaseId != proof.CaseId || link.Owner != active ||
                active.SessionId == Guid.Empty || active.DeviceId == Guid.Empty || active.DeviceRevision <= 0 ||
                active.Workplace != proof.Workplace || active.UserId != proof.UserId ||
                active.MembershipId != proof.MembershipId)
                return null;
            return proof;
        }

        public async Task<StationaryEndProof?> Verify(StationaryEndAttempt attempt, CancellationToken ct) =>
            Match(await reader.Verify(attempt, ct));

        public async Task<StationaryEndProof?> Recheck(StationaryEndAttempt attempt, CancellationToken ct) =>
            Match(await reader.Recheck(attempt, ct));
    }

    private static async Task<BoundReader> VerifyCaseLink(PendingStampJournal journal, EndClock clock,
        SimulatedStampReader reader, Guid caseId, OnlineStampAuthority mobile, CancellationToken ct)
    {
        var scope = mobile.Workplace.Person;
        var expected = new MobileBinding(caseId, mobile);
        var binding = new BoundReader(reader, expected) { Current = mobile };
        var station = journal.StationaryEnds(binding, clock);
        Task Denied(StationaryEndAttempt tap) => Refused(Failure.Forbidden, () =>
            station.Receive(scope.TenantId, scope.CompanyId, reader.Current.EventId, tap, ct));

        // Run with no mobile events and with a single known start. Neither
        // implies consent, a live login, or permission to select that case.
        var unbound = reader.Tap();
        await Denied(unbound);
        binding.Links = [expected];
        await Denied(unbound);
        binding.Current = null;
        await Denied(reader.Tap());
        binding.Current = mobile with { SessionId = Guid.NewGuid() };
        await Denied(reader.Tap());
        binding.Current = mobile with { DeviceRevision = mobile.DeviceRevision + 1 };
        await Denied(reader.Tap());
        binding.Current = mobile;
        binding.Links = [expected with { CaseId = Guid.NewGuid() }];
        await Denied(reader.Tap());
        binding.Links = [expected, expected with { Owner = mobile with { UserId = Guid.NewGuid() } }];
        await Denied(reader.Tap());
        Assert.Equal(0, clock.Reads);

        binding.Links = [expected];
        await Denied(reader.Tap(beforeRecheck: () =>
        {
            binding.Links = [];
            return Task.CompletedTask;
        }));
        Assert.Equal(1, clock.Reads);
        Assert.Empty(binding.Links);
        binding.Links = [expected];
        // Checking just the two current values against one another is
        // insufficient. Both may be replaced after a successful first check.
        foreach (var replacement in new[]
        {
            mobile with { SessionId = Guid.NewGuid() },
            mobile with { SessionId = Guid.NewGuid(), DeviceRevision = mobile.DeviceRevision + 1 },
            mobile with { DeviceId = Guid.NewGuid() }
        })
        {
            var before = clock.Reads;
            await Denied(reader.Tap(beforeRecheck: () =>
            {
                binding.Current = replacement;
                binding.Links = [expected with { Owner = replacement }];
                return Task.CompletedTask;
            }));
            Assert.Equal(before + 1, clock.Reads);
            Assert.Equal(replacement, binding.Current);
            binding.Current = mobile;
            binding.Links = [expected];
        }
        return binding;
    }
}
