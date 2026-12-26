using System.Collections.Concurrent;
using System.Security.Cryptography;
using CraftOS.TimeTracking;

namespace CraftOS.PostgreSql.Tests;

// Test-only, one simulated reader and one simulated card. They sign a
// server-issued nonce independently. Only the verifier sees the mapping to
// an employee or a case. No hardware, wire format or credential is shipped.
internal sealed class SimulatedStampReader(StationaryEndProof registration) : IStationaryEndVerifier, IDisposable
{
    private readonly ConcurrentDictionary<Guid, Challenge> challenges = new();
    private readonly ECDsa terminal = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa card = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa unknown = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    internal StationaryEndProof Current { get; set; } = registration;
    internal bool CardStopped { get; set; }
    internal bool TerminalStopped { get; set; }
    internal bool SessionExpired { get; set; }
    internal bool ChallengeExpired { get; set; }
    internal int Verifications;

    // A tap is the server's one-use challenge entry. Even a failed submission
    // needs a fresh challenge. An event ID can be retried with a new proof.
    internal StationaryEndAttempt Tap(bool registeredTerminal = true, bool registeredCard = true,
        Func<Task>? beforeRecheck = null)
    {
        var nonce = RandomNumberGenerator.GetBytes(32);
        var binding = Current with { ChallengeId = Guid.NewGuid() };
        var stationProof = (registeredTerminal ? terminal : unknown).SignData(nonce, HashAlgorithmName.SHA256);
        var cardProof = (registeredCard ? card : unknown).SignData(nonce, HashAlgorithmName.SHA256);
        var challenge = new Challenge(this, binding, nonce, stationProof, cardProof, beforeRecheck);
        if (!challenges.TryAdd(binding.ChallengeId, challenge)) throw new InvalidOperationException();
        return new(binding.ChallengeId);
    }

    public Task<StationaryEndProof?> Verify(StationaryEndAttempt attempt, CancellationToken ct) =>
        challenges.TryGetValue(attempt.ChallengeId, out var entry)
            ? entry.Verify(ct) : Task.FromResult<StationaryEndProof?>(null);

    public Task<StationaryEndProof?> Recheck(StationaryEndAttempt attempt, CancellationToken ct) =>
        challenges.TryRemove(attempt.ChallengeId, out var entry)
            ? entry.Recheck(ct) : Task.FromResult<StationaryEndProof?>(null);

    private sealed class Challenge(SimulatedStampReader reader, StationaryEndProof binding,
        byte[] nonce, byte[] stationProof, byte[] cardProof, Func<Task>? beforeRecheck)
    {
        private int used;
        private bool verified;

        private StationaryEndProof? Current() =>
            reader.ChallengeExpired || reader.SessionExpired || reader.CardStopped || reader.TerminalStopped ||
            (reader.Current with { ChallengeId = binding.ChallengeId }) != binding ? null : binding;

        public Task<StationaryEndProof?> Verify(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Interlocked.Increment(ref reader.Verifications);
            if (Interlocked.Exchange(ref used, 1) != 0) return Task.FromResult<StationaryEndProof?>(null);
            verified = reader.terminal.VerifyData(nonce, stationProof, HashAlgorithmName.SHA256) &&
                reader.card.VerifyData(nonce, cardProof, HashAlgorithmName.SHA256);
            return Task.FromResult(verified ? Current() : null);
        }

        public async Task<StationaryEndProof?> Recheck(CancellationToken ct)
        {
            if (!verified) return null;
            if (beforeRecheck is not null) await beforeRecheck();
            ct.ThrowIfCancellationRequested();
            return Current();
        }
    }

    public void Dispose()
    {
        challenges.Clear();
        terminal.Dispose();
        card.Dispose();
        unknown.Dispose();
    }
}
