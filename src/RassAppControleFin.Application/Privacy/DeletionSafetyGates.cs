namespace RassAppControleFin.Application.Privacy;

public enum DeletionProtectedOperation { ExistingSession, NewSession, RefreshSession, FinancialMutation, OwnershipMutation }
public interface IDeletionAccessBarrier
{
    Task<bool> IsBlockedAsync(string environmentId, string subject, CancellationToken ct);
}
// Prepared for authentication/session/command entry points; deliberately not wired
// into the API until a shared durable adapter and integration are approved.
public sealed class DeletionOperationGate(IDeletionAccessBarrier barrier)
{
    public async Task<bool> CanExecuteAsync(string environmentId, string subject,
        DeletionProtectedOperation operation, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(environmentId) || string.IsNullOrWhiteSpace(subject) || !Enum.IsDefined(operation))
            throw new ArgumentException("Invalid deletion operation scope.");
        return !await barrier.IsBlockedAsync(environmentId, subject, ct);
    }
}
// A restore procedure must read an independent, current exclusion registry BEFORE
// importing rows/reopening access. Reader failure propagates: never fail open.
public sealed class DeletionRestoreGate(IRestoreExclusionReader exclusions)
{
    public async Task<bool> CanRestoreAsync(string environmentId, string subject, byte[] key,
        CancellationToken ct = default)
    {
        var fingerprint = DeletionCheckpointCodec.Fingerprint(environmentId, subject, key);
        return !await exclusions.IsExcludedAsync(environmentId, fingerprint, ct);
    }
}