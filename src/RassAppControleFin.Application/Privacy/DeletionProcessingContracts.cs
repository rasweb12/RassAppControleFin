namespace RassAppControleFin.Application.Privacy;

public enum DeletionPhase { Pending, AccessBlocked, RestoreProtected, DataErased, IdentityDeleted, SessionsInvalidated, Verified, Completed }
public enum DeletionStatus { Pending, RetryPending, Blocked, Completed }
public enum DeletionCode { None, Busy, LeaseLost, DependencyUnavailable, PolicyNotApproved, ScopeMismatch,
    IdentityConfirmationRequired, SharedTenantResponsibility, LastSuperAdmin, LegalHold, VerificationFailed }
public sealed record DeletionJob(Guid RequestId, string EnvironmentId, string? Subject, string SubjectFingerprint,
    string PolicyId, DeletionPhase Phase, DeletionStatus Status, long Revision, DateTimeOffset RequestedAt,
    DateTimeOffset UpdatedAt, DeletionCode LastCode = DeletionCode.None)
{
    public int FormatVersion { get; init; } = 2;
    public void Validate()
    {
        if (FormatVersion != 2 || RequestId == Guid.Empty || string.IsNullOrWhiteSpace(EnvironmentId) || EnvironmentId.Length > 128
            || string.IsNullOrWhiteSpace(PolicyId) || PolicyId.Length > 128 || Revision < 0
            || SubjectFingerprint.Length != 64 || !SubjectFingerprint.All(Uri.IsHexDigit)
            || !Enum.IsDefined(Phase) || !Enum.IsDefined(Status) || !Enum.IsDefined(LastCode)
            || RequestedAt.Offset != TimeSpan.Zero || UpdatedAt.Offset != TimeSpan.Zero
            || UpdatedAt < RequestedAt) throw new InvalidOperationException("Invalid deletion checkpoint.");
        if (Phase == DeletionPhase.Completed)
        {
            if (Status != DeletionStatus.Completed || Subject is not null || LastCode != DeletionCode.None)
                throw new InvalidOperationException("Invalid completion receipt.");
        }
        else if (string.IsNullOrWhiteSpace(Subject) || Subject.Length > 256 || Status == DeletionStatus.Completed)
            throw new InvalidOperationException("Invalid deletion identity.");
    }
}
public sealed record DeletionTarget(Guid RequestId, string EnvironmentId, string Subject, string Fingerprint, string PolicyId);
public sealed record DeletionLease(DeletionJob Job, Guid LeaseId, long Fence);
public sealed record DeletionInvocation(DeletionTarget Target, DeletionPhase Step, string OperationId, long Fence, Guid LeaseId = default, long Revision = 0);
public sealed record DeletionAssessment(DeletionTarget Target, bool PolicyApproved, bool IdentityVerified,
    DateTimeOffset ConfirmedAt, bool OwnsSharedTenant, bool IsLastSuperAdmin, bool HasLegalHold);
public sealed record DeletionEffectEvidence(DeletionTarget Target, bool Confirmed);
public sealed record DeletionVerification(DeletionTarget Target, bool AppDataAbsent, bool ProviderIdentityAbsent,
    bool SessionsInvalid, bool ThirdPartyDataPreserved, bool RestoreExclusionRegistered);
public sealed record DeletionOutcome(Guid RequestId, DeletionPhase Phase, DeletionStatus Status, DeletionCode Code);

// Implementations must persist compare-and-swap checkpoints and fenced leases atomically.
public interface IDeletionJournal
{
    Task<DeletionLease?> AcquireAsync(Guid requestId, string environmentId, DateTimeOffset now, TimeSpan duration, CancellationToken ct);
    Task<bool> RenewAsync(DeletionLease lease, long revision, DateTimeOffset now, TimeSpan duration, CancellationToken ct);
    Task<bool> SaveAsync(DeletionLease lease, long expectedRevision, DeletionJob next, DateTimeOffset now, CancellationToken ct);
    Task ReleaseAsync(DeletionLease lease, CancellationToken ct);
}
public sealed record DeletionSafetyEvidence(DeletionTarget Target, bool LeaseOwned, bool AccessBlocked, bool RestoreExclusionConfirmed);
public interface IRestoreExclusionReader
{
    Task<bool> IsExcludedAsync(string environmentId, string fingerprint, CancellationToken ct);
}
public interface IDeletionApplicationEffects : IRestoreExclusionReader
{
    // Re-evaluate dependencies on resume. Blocking access must fence new sessions,
    // financial mutations and new ownership/role dependencies before any erasure.
    Task<DeletionAssessment> AssessAsync(DeletionTarget target, CancellationToken ct);
    Task<DeletionEffectEvidence> BlockAccessAsync(DeletionInvocation invocation, CancellationToken ct);
    Task<DeletionEffectEvidence> RegisterRestoreExclusionAsync(DeletionInvocation invocation, CancellationToken ct);
    Task<DeletionSafetyEvidence> CheckSafetyAsync(DeletionInvocation invocation, CancellationToken ct);
    Task<DeletionEffectEvidence> EraseApprovedDataAsync(DeletionInvocation invocation, CancellationToken ct);
    Task<DeletionEffectEvidence> InvalidateSessionsAsync(DeletionInvocation invocation, CancellationToken ct);
    Task<DeletionVerification> VerifyAsync(DeletionInvocation invocation, CancellationToken ct);
}
public interface IDeletionIdentityProvider
{
    // Verify exact identity/environment and confirmed deletion or prior absence.
    // The same OperationId must be safe after a lost response or checkpoint failure.
    Task<bool> ReadyForScopeAsync(DeletionTarget target, CancellationToken ct);
    Task<DeletionEffectEvidence> DeleteAndConfirmAsync(DeletionInvocation invocation, CancellationToken ct);
}
public sealed class UnconfiguredDeletionProvider : IDeletionIdentityProvider
{
    public Task<bool> ReadyForScopeAsync(DeletionTarget target, CancellationToken ct) => Task.FromResult(false);
    public Task<DeletionEffectEvidence> DeleteAndConfirmAsync(DeletionInvocation invocation, CancellationToken ct)
        => throw new DeletionDependencyUnavailableException();
}
public sealed class DeletionDependencyUnavailableException : Exception { }

public sealed class DeletionLeaseLostException : Exception { }
