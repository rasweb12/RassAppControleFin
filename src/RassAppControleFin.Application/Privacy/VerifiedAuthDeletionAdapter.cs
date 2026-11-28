namespace RassAppControleFin.Application.Privacy;

public enum ProviderRemovalStatus { Deleted, AlreadyAbsent, Unavailable, Rejected }
// The real Managed Auth endpoint/credentials contract must be verified separately.
// This port deliberately has no default HTTP implementation or URL fallback.
public interface IVerifiedIdentityDeletionTransport
{
    bool SupportsEnvironment(string environmentId);
    // Dispatcher must also enforce fencing at dispatch; this check alone cannot
    // make an external HTTP side effect atomic with the local journal.
    Task<bool> OwnsInvocationAsync(DeletionInvocation invocation, CancellationToken ct) => Task.FromResult(false);
    Task<ProviderRemovalStatus> RemoveAsync(DeletionInvocation invocation, CancellationToken ct);
    Task<DeletionEffectEvidence> ConfirmAbsentAsync(DeletionTarget target, CancellationToken ct);
}
public sealed class VerifiedAuthDeletionAdapter(IVerifiedIdentityDeletionTransport transport) : IDeletionIdentityProvider
{
    public Task<bool> ReadyForScopeAsync(DeletionTarget target, CancellationToken ct)
        => Task.FromResult(transport.SupportsEnvironment(target.EnvironmentId));
    public async Task<DeletionEffectEvidence> DeleteAndConfirmAsync(DeletionInvocation invocation, CancellationToken ct)
    {
        if (invocation.Step != DeletionPhase.IdentityDeleted || !transport.SupportsEnvironment(invocation.Target.EnvironmentId))
            throw new DeletionDependencyUnavailableException();
        if (invocation.LeaseId == Guid.Empty || invocation.Fence <= 0 || invocation.Revision < 0)
            throw new DeletionLeaseLostException();
        if (!await transport.OwnsInvocationAsync(invocation, ct)) throw new DeletionLeaseLostException();
        var status = await transport.RemoveAsync(invocation, ct);
        if (status is not (ProviderRemovalStatus.Deleted or ProviderRemovalStatus.AlreadyAbsent))
            return new(invocation.Target, false);
        var verified = await transport.ConfirmAbsentAsync(invocation.Target, ct);
        return verified.Target == invocation.Target ? verified : new(invocation.Target, false);
    }
}
