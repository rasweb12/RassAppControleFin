namespace RassAppControleFin.Application.Privacy;

// Deliberately not registered in the normal API: only a separately approved worker
// may provide a journal, a verified provider and privileged, scoped effect adapters.
public sealed class AccountDeletionProcessor(IDeletionJournal journal, IDeletionApplicationEffects app,
    IDeletionIdentityProvider provider, TimeProvider clock, string environmentId,
    TimeSpan identityFreshness, TimeSpan leaseDuration)
{
    public async Task<DeletionOutcome> RunAsync(Guid requestId, CancellationToken ct = default)
    {
        if (requestId == Guid.Empty || string.IsNullOrWhiteSpace(environmentId)
            || identityFreshness <= TimeSpan.Zero || leaseDuration <= TimeSpan.Zero)
            throw new ArgumentException("Invalid processor configuration.");
        var lease = await journal.AcquireAsync(requestId, environmentId, clock.GetUtcNow(), leaseDuration, ct);
        if (lease is null) return new(requestId, DeletionPhase.Pending, DeletionStatus.RetryPending, DeletionCode.Busy);
        var job = lease.Job;
        try
        {
            job.Validate();
            if (job.RequestId != requestId || job.EnvironmentId != environmentId)
                return new(requestId, job.Phase, DeletionStatus.Blocked, DeletionCode.ScopeMismatch);
            if (job.Phase == DeletionPhase.Completed) return Outcome(job);
            var target = new DeletionTarget(job.RequestId, job.EnvironmentId, job.Subject!, job.SubjectFingerprint, job.PolicyId);
            var assessment = await app.AssessAsync(target, ct);
            var blocked = Check(assessment, target, job.Phase == DeletionPhase.Pending);
            if (blocked != DeletionCode.None) return await MarkAsync(DeletionStatus.Blocked, blocked);
            if (!await provider.ReadyForScopeAsync(target, ct))
                return await MarkAsync(DeletionStatus.RetryPending, DeletionCode.DependencyUnavailable);
            while (job.Phase != DeletionPhase.Completed)
            {
                ct.ThrowIfCancellationRequested();
                if (!await journal.RenewAsync(lease, job.Revision, clock.GetUtcNow(), leaseDuration, ct))
                    return new(requestId, job.Phase, DeletionStatus.RetryPending, DeletionCode.LeaseLost);
                var next = (DeletionPhase)((int)job.Phase + 1);
                var invocation = new DeletionInvocation(target, next, $"{requestId:N}:{next}", lease.Fence, lease.LeaseId, job.Revision);
                if (next >= DeletionPhase.DataErased)
                {
                    var safety = await app.CheckSafetyAsync(invocation, ct);
                    if (safety.Target != target) return await MarkAsync(DeletionStatus.Blocked, DeletionCode.ScopeMismatch);
                    if (!safety.LeaseOwned)
                        return new(requestId, job.Phase, DeletionStatus.RetryPending, DeletionCode.LeaseLost);
                    if (!safety.AccessBlocked || !safety.RestoreExclusionConfirmed)
                        return await MarkAsync(DeletionStatus.Blocked, DeletionCode.VerificationFailed);
                }
                // Every adapter must verify this target and fencing token in the
                // same transaction as its side effect; never accept arbitrary ids.
                DeletionEffectEvidence? effect = next switch
                {
                    DeletionPhase.AccessBlocked => await app.BlockAccessAsync(invocation, ct),
                    DeletionPhase.RestoreProtected => await app.RegisterRestoreExclusionAsync(invocation, ct),
                    DeletionPhase.DataErased => await app.EraseApprovedDataAsync(invocation, ct),
                    DeletionPhase.IdentityDeleted => await provider.DeleteAndConfirmAsync(invocation, ct),
                    DeletionPhase.SessionsInvalidated => await app.InvalidateSessionsAsync(invocation, ct),
                    _ => null
                };
                if (next <= DeletionPhase.SessionsInvalidated && effect is null)
                    return await MarkAsync(DeletionStatus.RetryPending, DeletionCode.DependencyUnavailable);
                if (effect is not null && (effect.Target != target || !effect.Confirmed))
                    return await MarkAsync(DeletionStatus.RetryPending, effect.Target != target
                        ? DeletionCode.ScopeMismatch : DeletionCode.DependencyUnavailable);
                if (next == DeletionPhase.RestoreProtected
                    && !await app.IsExcludedAsync(target.EnvironmentId, target.Fingerprint, ct))
                    return await MarkAsync(DeletionStatus.RetryPending, DeletionCode.VerificationFailed);
                if (next is DeletionPhase.Verified or DeletionPhase.Completed)
                {
                    var verification = await app.VerifyAsync(invocation, ct);
                    if (verification.Target != target) return await MarkAsync(DeletionStatus.Blocked, DeletionCode.ScopeMismatch);
                    if (!verification.AppDataAbsent || !verification.ProviderIdentityAbsent || !verification.SessionsInvalid
                        || !verification.ThirdPartyDataPreserved || !verification.RestoreExclusionRegistered)
                        return await MarkAsync(DeletionStatus.Blocked, DeletionCode.VerificationFailed);
                }
                var updated = job with { Phase = next, Status = next == DeletionPhase.Completed
                    ? DeletionStatus.Completed : DeletionStatus.Pending, LastCode = DeletionCode.None,
                    Revision = checked(job.Revision + 1), UpdatedAt = clock.GetUtcNow(),
                    Subject = next == DeletionPhase.Completed ? null : job.Subject };
                DeletionCheckpointCodec.ValidateTransition(job, updated);
                if (!await journal.SaveAsync(lease, job.Revision, updated, clock.GetUtcNow(), ct))
                    return new(requestId, job.Phase, DeletionStatus.RetryPending, DeletionCode.LeaseLost);
                job = updated;
            }
            return Outcome(job);
        }
        catch (DeletionLeaseLostException)
        { return new(requestId, job.Phase, DeletionStatus.RetryPending, DeletionCode.LeaseLost); }
        catch (DeletionDependencyUnavailableException)
        { return await MarkAsync(DeletionStatus.RetryPending, DeletionCode.DependencyUnavailable); }
        finally { await journal.ReleaseAsync(lease, CancellationToken.None); }

        async Task<DeletionOutcome> MarkAsync(DeletionStatus status, DeletionCode code)
        {
            var updated = job with { Status = status, LastCode = code, UpdatedAt = clock.GetUtcNow(), Revision = checked(job.Revision + 1) };
            DeletionCheckpointCodec.ValidateTransition(job, updated);
            if (!await journal.SaveAsync(lease, job.Revision, updated, clock.GetUtcNow(), ct))
                return new(requestId, job.Phase, DeletionStatus.RetryPending, DeletionCode.LeaseLost);
            job = updated;
            return Outcome(job);
        }
    }
    private DeletionCode Check(DeletionAssessment assessment, DeletionTarget target, bool requireRecentIdentity)
    {
        if (assessment.Target != target) return DeletionCode.ScopeMismatch;
        if (!assessment.PolicyApproved) return DeletionCode.PolicyNotApproved;
        if (assessment.HasLegalHold) return DeletionCode.LegalHold;
        if (assessment.OwnsSharedTenant) return DeletionCode.SharedTenantResponsibility;
        if (assessment.IsLastSuperAdmin) return DeletionCode.LastSuperAdmin;
        var now = clock.GetUtcNow();
        if (requireRecentIdentity && (!assessment.IdentityVerified || assessment.ConfirmedAt.Offset != TimeSpan.Zero
            || assessment.ConfirmedAt > now || now - assessment.ConfirmedAt > identityFreshness))
            return DeletionCode.IdentityConfirmationRequired;
        return DeletionCode.None;
    }
    private static DeletionOutcome Outcome(DeletionJob job) => new(job.RequestId, job.Phase, job.Status, job.LastCode);
}
