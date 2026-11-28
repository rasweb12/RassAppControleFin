using System.Text.Json;
using RassAppControleFin.Application.Privacy;
using Xunit;

namespace RassAppControleFin.UnitTests;

public sealed class AccountDeletionProcessorTests
{
    [Fact]
    public async Task Completes_only_after_data_provider_sessions_restore_registry_and_verification()
    {
        var c = new Context();
        var thirdParty = c.Effects.Rows.Where(x => x.User == "bob").ToArray();
        var result = await c.Processor().RunAsync(c.Id);
        Assert.Equal(DeletionStatus.Completed, result.Status);
        Assert.Equal(DeletionPhase.Completed, result.Phase);
        Assert.True(c.Effects.AccessBlocked);
        Assert.True(c.Provider.Absent);
        Assert.True(c.Effects.SessionsInvalid);
        Assert.True(c.Effects.RestoreRegistered);
        Assert.DoesNotContain(c.Effects.Rows, x => x.User == "alice");
        Assert.Equal(thirdParty, c.Effects.Rows.Where(x => x.User == "bob"));
        var completed = c.Journal.Job;
        Assert.Null(completed.Subject);
        Assert.DoesNotContain("alice", DeletionCheckpointCodec.Serialize(completed));
        Assert.Equal(completed, DeletionCheckpointCodec.Deserialize(DeletionCheckpointCodec.Serialize(completed)));
        var calls = c.Effects.Applied;
        Assert.Equal(DeletionStatus.Completed, (await c.Processor().RunAsync(c.Id)).Status);
        Assert.Equal(completed, c.Journal.Job);
        Assert.Equal(calls, c.Effects.Applied);
        Assert.Equal(1, c.Provider.Deletions);
    }

    [Theory]
    [InlineData("policy", DeletionCode.PolicyNotApproved)]
    [InlineData("identity", DeletionCode.IdentityConfirmationRequired)]
    [InlineData("expired", DeletionCode.IdentityConfirmationRequired)]
    [InlineData("future", DeletionCode.IdentityConfirmationRequired)]
    [InlineData("shared", DeletionCode.SharedTenantResponsibility)]
    [InlineData("admin", DeletionCode.LastSuperAdmin)]
    [InlineData("hold", DeletionCode.LegalHold)]
    [InlineData("scope", DeletionCode.ScopeMismatch)]
    public async Task Safety_blocks_before_any_destructive_effect(string guard, DeletionCode expected)
    {
        var c = new Context();
        c.Effects.Guard = guard;
        var original = c.Effects.Rows.ToArray();
        var result = await c.Processor().RunAsync(c.Id);
        Assert.Equal(DeletionStatus.Blocked, result.Status);
        Assert.Equal(expected, result.Code);
        Assert.Equal(DeletionPhase.Pending, result.Phase);
        Assert.Equal(original, c.Effects.Rows);
        Assert.Equal(0, c.Effects.Applied);
        Assert.Equal(0, c.Provider.Deletions);
    }

    [Fact]
    public async Task Missing_provider_contract_cannot_erase_data_or_block_the_account()
    {
        var c = new Context();
        var result = await c.Processor(new UnconfiguredDeletionProvider()).RunAsync(c.Id);
        Assert.Equal(DeletionCode.DependencyUnavailable, result.Code);
        Assert.Equal(DeletionStatus.RetryPending, result.Status);
        Assert.False(c.Effects.AccessBlocked);
        Assert.Equal(0, c.Effects.Applied);
    }

    [Fact]
    public async Task Provider_failure_after_delete_resumes_without_repeating_data_erasure()
    {
        var c = new Context();
        c.Provider.LoseResponseOnce = true;
        var first = await c.Processor().RunAsync(c.Id);
        Assert.Equal(DeletionPhase.DataErased, first.Phase);
        Assert.Equal(DeletionStatus.RetryPending, first.Status);
        Assert.True(c.Provider.Absent);
        Assert.False(c.Effects.SessionsInvalid);
        var snapshot = c.Journal.Export();
        c.Journal = Journal.Restore(snapshot);
        var second = await c.Processor().RunAsync(c.Id);
        Assert.Equal(DeletionStatus.Completed, second.Status);
        Assert.Equal(1, c.Effects.Erasures);
        Assert.Equal(1, c.Provider.Deletions);
        Assert.Equal(2, c.Provider.Attempts);
        Assert.Single(c.Provider.Operations.Distinct());
    }

    [Fact]
    public async Task Lost_checkpoint_after_side_effect_reuses_the_same_operation_on_resume()
    {
        var c = new Context();
        c.Journal.FailSaveOnce = DeletionPhase.DataErased;
        var first = await c.Processor().RunAsync(c.Id);
        Assert.Equal(DeletionCode.LeaseLost, first.Code);
        Assert.Equal(DeletionPhase.RestoreProtected, c.Journal.Job.Phase);
        Assert.Equal(1, c.Effects.Erasures);
        Assert.Equal(DeletionStatus.Completed, (await c.Processor().RunAsync(c.Id)).Status);
        Assert.Equal(1, c.Effects.Erasures);
        Assert.Equal(2, c.Effects.EraseAttempts);
    }

    [Fact]
    public async Task Concurrent_workers_do_not_process_the_same_request()
    {
        var c = new Context();
        c.Effects.PauseBlock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = c.Processor().RunAsync(c.Id);
        await c.Effects.BlockStarted.Task;
        var second = await c.Processor().RunAsync(c.Id);
        Assert.Equal(DeletionCode.Busy, second.Code);
        c.Effects.PauseBlock.SetResult(true);
        Assert.Equal(DeletionStatus.Completed, (await first).Status);
        Assert.Equal(1, c.Effects.Erasures);
        Assert.Equal(1, c.Provider.Deletions);
    }

    [Fact]
    public async Task Expired_fencing_token_cannot_overwrite_new_worker_checkpoint()
    {
        var c = new Context();
        var now = c.Clock.GetUtcNow();
        var old = (await c.Journal.AcquireAsync(c.Id, "memory-only", now, TimeSpan.FromMinutes(1), default))!;
        c.Clock.Now += TimeSpan.FromMinutes(2);
        var current = (await c.Journal.AcquireAsync(c.Id, "memory-only", c.Clock.Now, TimeSpan.FromMinutes(1), default))!;
        Assert.True(current.Fence > old.Fence);
        Assert.False(await c.Journal.SaveAsync(old, 0, old.Job with { Revision = 1 }, c.Clock.Now, default));
        await c.Journal.ReleaseAsync(old, default);
        Assert.False(await c.Journal.RenewAsync(old, 0, c.Clock.Now, TimeSpan.FromMinutes(1), default));
        Assert.True(await c.Journal.RenewAsync(current, 0, c.Clock.Now, TimeSpan.FromMinutes(1), default));
        await c.Journal.ReleaseAsync(current, default);
    }

    [Theory]
    [InlineData("app")]
    [InlineData("provider")]
    [InlineData("sessions")]
    [InlineData("third-party")]
    [InlineData("restore")]
    public async Task Failed_final_verification_never_marks_completed(string failure)
    {
        var c = new Context();
        c.Effects.VerificationFailure = failure;
        var result = await c.Processor().RunAsync(c.Id);
        Assert.Equal(DeletionStatus.Blocked, result.Status);
        Assert.Equal(DeletionCode.VerificationFailed, result.Code);
        Assert.NotNull(c.Journal.Job.Subject);
        c.Effects.VerificationFailure = "";
        Assert.Equal(DeletionStatus.Completed, (await c.Processor().RunAsync(c.Id)).Status);
        Assert.Equal(1, c.Effects.Erasures);
    }

    [Fact]
    public async Task Provider_evidence_for_another_identity_is_not_accepted()
    {
        var c = new Context();
        c.Provider.WrongSubject = true;
        var result = await c.Processor().RunAsync(c.Id);
        Assert.NotEqual(DeletionStatus.Completed, result.Status);
        Assert.Equal(DeletionCode.ScopeMismatch, result.Code);
        Assert.False(c.Effects.SessionsInvalid);
    }

    [Fact]
    public async Task Another_environment_cannot_claim_the_job()
    {
        var c = new Context();
        var processor = new AccountDeletionProcessor(c.Journal, c.Effects, c.Provider, c.Clock,
            "another-environment", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1));
        Assert.Equal(DeletionCode.Busy, (await processor.RunAsync(c.Id)).Code);
        Assert.Equal(0, c.Effects.Applied);
    }

    [Fact]
    public void Checkpoint_validation_and_pseudonymous_restore_key_are_scope_bound()
    {
        var c = new Context();
        var key = Enumerable.Repeat((byte)0x54, 32).ToArray(); // synthetic, never a production key
        Assert.NotEqual(DeletionCheckpointCodec.Fingerprint("memory-only", "alice", key),
            DeletionCheckpointCodec.Fingerprint("another-environment", "alice", key));
        Assert.NotEqual(DeletionCheckpointCodec.Fingerprint("memory-only", "alice", key),
            DeletionCheckpointCodec.Fingerprint("memory-only", "bob", key));
        Assert.Throws<ArgumentException>(() => DeletionCheckpointCodec.Fingerprint("memory-only", "alice", []));
        Assert.Throws<InvalidOperationException>(() => (c.Journal.Job with
            { Phase = DeletionPhase.Completed, Status = DeletionStatus.Completed }).Validate());
    }

    [Fact]
    public async Task Restore_record_is_persisted_and_read_back_before_any_erasure()
    {
        var c = new Context();
        Assert.Equal(DeletionStatus.Completed, (await c.Processor().RunAsync(c.Id)).Status);
        Assert.Equal(new[] { "block", "restore.persist", "restore.confirm" }, c.Events.Take(3));
        Assert.True(c.Events.IndexOf("restore.persist") < c.Events.IndexOf("erase"));
        Assert.True(c.Events.IndexOf("erase") < c.Events.IndexOf("provider.delete"));
        Assert.Equal(1, c.Effects.RestoreWrites);
    }
    [Fact]
    public async Task Unconfirmed_restore_persistence_stops_before_erasure_and_retries_idempotently()
    {
        var c = new Context(); c.Effects.HideRestoreConfirmation = true;
        Assert.Equal(DeletionCode.VerificationFailed, (await c.Processor().RunAsync(c.Id)).Code);
        Assert.Equal(DeletionPhase.AccessBlocked, c.Journal.Job.Phase);
        Assert.Equal(0, c.Effects.Erasures); Assert.Equal(0, c.Provider.Deletions);
        Assert.True(c.Effects.RestoreRegistered);
        c.Effects.HideRestoreConfirmation = false;
        Assert.Equal(DeletionStatus.Completed, (await c.Processor().RunAsync(c.Id)).Status);
        Assert.Equal(1, c.Effects.RestoreWrites); Assert.Equal(1, c.Effects.Erasures);
    }
    [Fact]
    public async Task Crash_after_restore_write_before_checkpoint_preserves_record_and_block()
    {
        var c = new Context(); c.Journal.FailSaveOnce = DeletionPhase.RestoreProtected;
        Assert.Equal(DeletionCode.LeaseLost, (await c.Processor().RunAsync(c.Id)).Code);
        Assert.Equal(0, c.Effects.Erasures); Assert.True(c.Effects.AccessBlocked);
        Assert.True(c.Effects.RestoreRegistered);
        var savedSafety = c.Effects.ExportSafety();
        c.Journal = Journal.Restore(c.Journal.Export());
        c.Effects = new Effects(c); c.Effects.ImportSafety(savedSafety);
        Assert.False(await new DeletionOperationGate(c.Effects).CanExecuteAsync("memory-only", "alice", DeletionProtectedOperation.ExistingSession));
        Assert.Equal(DeletionStatus.Completed, (await c.Processor().RunAsync(c.Id)).Status);
        Assert.Equal(1, c.Effects.RestoreWrites); Assert.Equal(1, c.Provider.Deletions);
    }
    [Theory]
    [InlineData(DeletionProtectedOperation.ExistingSession)]
    [InlineData(DeletionProtectedOperation.NewSession)]
    [InlineData(DeletionProtectedOperation.RefreshSession)]
    [InlineData(DeletionProtectedOperation.FinancialMutation)]
    [InlineData(DeletionProtectedOperation.OwnershipMutation)]
    public async Task Operations_are_blocked_during_deletion_without_affecting_third_parties(DeletionProtectedOperation operation)
    {
        var c = new Context(); var gate = new DeletionOperationGate(c.Effects);
        Assert.True(await gate.CanExecuteAsync("memory-only", "alice", operation));
        c.Effects.HideRestoreConfirmation = true;
        await c.Processor().RunAsync(c.Id);
        Assert.False(await gate.CanExecuteAsync("memory-only", "alice", operation));
        Assert.True(await gate.CanExecuteAsync("memory-only", "bob", operation));
        Assert.True(await gate.CanExecuteAsync("other-environment", "alice", operation));
    }
    [Theory]
    [InlineData(DeletionPhase.DataErased)]
    [InlineData(DeletionPhase.SessionsInvalidated)]
    public async Task Expiry_between_precheck_and_effect_rejects_the_old_worker(DeletionPhase effect)
    {
        var c = new Context(); c.Effects.ExpireBeforeEffect = effect;
        Assert.Equal(DeletionCode.LeaseLost, (await c.Processor().RunAsync(c.Id)).Code);
        if (effect == DeletionPhase.DataErased) Assert.Equal(0, c.Effects.Erasures);
        else Assert.False(c.Effects.SessionsInvalid);
        Assert.Equal(DeletionStatus.Completed, (await c.Processor().RunAsync(c.Id)).Status);
        Assert.Equal(1, c.Effects.Erasures); Assert.Equal(1, c.Provider.Deletions);
    }
    [Fact]
    public async Task Expiry_before_provider_dispatch_cannot_delete_identity()
    {
        var c = new Context(); c.Provider.ExpireBeforeDelete = true;
        Assert.Equal(DeletionCode.LeaseLost, (await c.Processor().RunAsync(c.Id)).Code);
        Assert.Equal(0, c.Provider.Deletions); Assert.True(c.Effects.RestoreRegistered);
        Assert.Equal(DeletionStatus.Completed, (await c.Processor().RunAsync(c.Id)).Status);
        Assert.Equal(1, c.Effects.Erasures); Assert.Equal(1, c.Provider.Deletions);
    }
    [Fact]
    public async Task Expired_worker_resuming_after_new_worker_finishes_cannot_apply_effects()
    {
        var c = new Context();
        c.Effects.PauseBlock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var old = c.Processor().RunAsync(c.Id); await c.Effects.BlockStarted.Task;
        c.Clock.Now += TimeSpan.FromMinutes(2);
        var pause = c.Effects.PauseBlock; c.Effects.PauseBlock = null;
        Assert.Equal(DeletionStatus.Completed, (await c.Processor().RunAsync(c.Id)).Status);
        var applied = c.Effects.Applied; pause.SetResult(true);
        Assert.Equal(DeletionCode.LeaseLost, (await old).Code);
        Assert.Equal(applied, c.Effects.Applied); Assert.Equal(1, c.Effects.Erasures);
    }
    [Fact]
    public async Task Interrupted_deletion_excludes_subject_from_old_backup_and_fails_closed_if_registry_unavailable()
    {
        var c = new Context(); c.Provider.LoseResponseOnce = true;
        await c.Processor().RunAsync(c.Id);
        var key = Enumerable.Repeat((byte)0x54, 32).ToArray();
        var backup = new[] { "alice", "bob" }; var gate = new DeletionRestoreGate(c.Effects);
        var allowed = new List<string>();
        foreach (var subject in backup)
            if (await gate.CanRestoreAsync("memory-only", subject, key)) allowed.Add(subject);
        Assert.Equal(new[] { "bob" }, allowed);
        Assert.True(await gate.CanRestoreAsync("other-environment", "alice", key));
        c.Effects.RestoreReadUnavailable = true;
        await Assert.ThrowsAsync<DeletionDependencyUnavailableException>(() => gate.CanRestoreAsync("memory-only", "alice", key));
        Assert.Equal(DeletionCode.DependencyUnavailable, (await c.Processor().RunAsync(c.Id)).Code);
        Assert.NotEqual(DeletionStatus.Completed, c.Journal.Job.Status);
    }
    [Fact]
    public async Task Session_barrier_unavailability_does_not_allow_operations()
    {
        var c = new Context(); c.Effects.AccessReadUnavailable = true;
        await Assert.ThrowsAsync<DeletionDependencyUnavailableException>(() => new DeletionOperationGate(c.Effects)
            .CanExecuteAsync("memory-only", "alice", DeletionProtectedOperation.FinancialMutation));
    }
    [Fact]
    public async Task Cancellation_before_first_side_effect_does_not_erase_and_can_resume_same_request()
    {
        var c = new Context(); c.Effects.PauseBlock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        var pending = c.Processor().RunAsync(c.Id, cancellation.Token);
        await c.Effects.BlockStarted.Task; cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(0, c.Effects.Applied); Assert.Equal(0, c.Provider.Deletions);
        c.Effects.PauseBlock = null;
        Assert.Equal(DeletionStatus.Completed, (await c.Processor().RunAsync(c.Id)).Status);
        Assert.Equal(1, c.Effects.Erasures); Assert.Equal(1, c.Effects.RestoreWrites);
    }
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class Context
    {
        public Guid Id { get; } = Guid.NewGuid();
        public Clock Clock { get; } = new();
        public Journal Journal;
        public Effects Effects;
        public Provider Provider;
        public List<string> Events = [];
        public Context()
        {
            var key = Enumerable.Repeat((byte)0x54, 32).ToArray();
            Journal = new(new(Id, "memory-only", "alice", DeletionCheckpointCodec.Fingerprint("memory-only", "alice", key),
                "synthetic-approved-policy", DeletionPhase.Pending, DeletionStatus.Pending, 0, Clock.Now, Clock.Now));
            Effects = new(this);
            Provider = new(this);
        }
        public AccountDeletionProcessor Processor(IDeletionIdentityProvider? provider = null) =>
            new(Journal, Effects, provider ?? Provider, Clock, "memory-only", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1));
    }
    // Serialized snapshots model a durable journal across processor/repository restarts.
    // This verifies the state/CAS contract, not actual disk or PostgreSQL durability.
    private sealed class Journal(DeletionJob job) : IDeletionJournal
    {
        private readonly object _gate = new();
        private string _snapshot = DeletionCheckpointCodec.Serialize(job);
        private Guid? _lease;
        private DateTimeOffset _until;
        private long _fence;
        public DeletionPhase? FailSaveOnce;
        public DeletionJob Job => DeletionCheckpointCodec.Deserialize(_snapshot);
        public string Export() => _snapshot;
        public static Journal Restore(string snapshot) => new(DeletionCheckpointCodec.Deserialize(snapshot));
        public Task<DeletionLease?> AcquireAsync(Guid id, string environment, DateTimeOffset now, TimeSpan duration, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            lock (_gate)
            {
                var current = Job;
                if (id != current.RequestId || environment != current.EnvironmentId || (_lease is not null && _until > now))
                    return Task.FromResult<DeletionLease?>(null);
                _lease = Guid.NewGuid(); _until = now + duration; _fence++;
                return Task.FromResult<DeletionLease?>(new(current, _lease.Value, _fence));
            }
        }
        private bool Owns(DeletionLease lease, DateTimeOffset now) =>
            _lease == lease.LeaseId && _fence == lease.Fence && _until > now;
        public Task<bool> RenewAsync(DeletionLease lease, long revision, DateTimeOffset now, TimeSpan duration, CancellationToken ct)
        {
            lock (_gate)
            {
                if (!Owns(lease, now) || Job.Revision != revision) return Task.FromResult(false);
                _until = now + duration; return Task.FromResult(true);
            }
        }
        public Task<bool> SaveAsync(DeletionLease lease, long revision, DeletionJob next, DateTimeOffset now, CancellationToken ct)
        {
            lock (_gate)
            {
                if (!Owns(lease, now) || Job.Revision != revision || next.Revision != revision + 1) return Task.FromResult(false);
                if (FailSaveOnce == next.Phase) { FailSaveOnce = null; return Task.FromResult(false); }
                _snapshot = DeletionCheckpointCodec.Serialize(next); return Task.FromResult(true);
            }
        }
        public bool IsOwner(DeletionInvocation call, DateTimeOffset now)
        {
            lock (_gate) return _lease == call.LeaseId && _fence == call.Fence && _until > now
                && Job.Revision == call.Revision && Job.RequestId == call.Target.RequestId
                && Job.EnvironmentId == call.Target.EnvironmentId && Job.Subject == call.Target.Subject
                && Job.SubjectFingerprint == call.Target.Fingerprint && Job.PolicyId == call.Target.PolicyId;
        }
        public void Apply(DeletionInvocation call, DateTimeOffset now, Action effect)
        {
            lock (_gate)
            {
                if (!IsOwner(call, now)) throw new DeletionLeaseLostException();
                effect(); // ownership and effect use the same simulated transaction lock
            }
        }
        public Task ReleaseAsync(DeletionLease lease, CancellationToken ct)
        {
            lock (_gate) { if (_lease == lease.LeaseId && _fence == lease.Fence) _lease = null; }
            return Task.CompletedTask;
        }
    }
    private sealed record Row(string User, string Tenant, decimal Value);
    private sealed class Effects(Context context) : IDeletionApplicationEffects, IDeletionAccessBarrier
    {
        public List<Row> Rows = [new("alice", "a", 100), new("alice", "b", 200), new("bob", "a", 999)];
        public string Guard = "";
        public string VerificationFailure = "";
        public int Applied, Erasures, EraseAttempts, RestoreWrites;
        public bool AccessBlocked, SessionsInvalid, RestoreRegistered, HideRestoreConfirmation, RestoreReadUnavailable, AccessReadUnavailable;
        public DeletionPhase? ExpireBeforeEffect;
        public TaskCompletionSource<bool>? PauseBlock;
        public TaskCompletionSource<bool> BlockStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly HashSet<string> _operations = [];
        public readonly HashSet<(string Environment, string Fingerprint)> Exclusions = [];
        private readonly HashSet<(string Environment, string Subject)> _blocked = [];
        public sealed record SafetySnapshot(string[][] Exclusions, string[][] Blocks, string[] Operations, int Writes, int Applied);
        public string ExportSafety() => JsonSerializer.Serialize(new SafetySnapshot(
            Exclusions.Select(x => new[] { x.Environment, x.Fingerprint }).ToArray(),
            _blocked.Select(x => new[] { x.Environment, x.Subject }).ToArray(), _operations.ToArray(), RestoreWrites, Applied));
        public void ImportSafety(string json)
        {
            var snapshot = JsonSerializer.Deserialize<SafetySnapshot>(json)!;
            foreach (var entry in snapshot.Exclusions) Exclusions.Add((entry[0], entry[1]));
            foreach (var entry in snapshot.Blocks) _blocked.Add((entry[0], entry[1]));
            foreach (var operation in snapshot.Operations) _operations.Add(operation);
            RestoreWrites = snapshot.Writes; Applied = snapshot.Applied;
            RestoreRegistered = Exclusions.Count > 0; AccessBlocked = _blocked.Count > 0;
        }
        public Task<DeletionAssessment> AssessAsync(DeletionTarget target, CancellationToken ct) =>
            Task.FromResult(new DeletionAssessment(Guard == "scope" ? target with { Subject = "bob" } : target,
                Guard != "policy", Guard != "identity", context.Clock.Now + (Guard == "future"
                    ? TimeSpan.FromMinutes(1) : Guard == "expired" ? -TimeSpan.FromMinutes(10) : -TimeSpan.FromMinutes(1)),
                Guard == "shared", Guard == "admin", Guard == "hold"));
        private void Apply(DeletionInvocation call, Action effect)
        {
            if (ExpireBeforeEffect == call.Step) { context.Clock.Now += TimeSpan.FromMinutes(2); ExpireBeforeEffect = null; }
            context.Journal.Apply(call, context.Clock.Now, effect);
        }
        public async Task<DeletionEffectEvidence> BlockAccessAsync(DeletionInvocation call, CancellationToken ct)
        {
            BlockStarted.TrySetResult(true);
            if (PauseBlock is not null) await PauseBlock.Task.WaitAsync(ct);
            Apply(call, () =>
            {
                if (_operations.Add(call.OperationId)) { Applied++; AccessBlocked = true; _blocked.Add((call.Target.EnvironmentId, call.Target.Subject)); context.Events.Add("block"); }
            });
            return new(call.Target, true);
        }
        public Task<bool> IsBlockedAsync(string environmentId, string subject, CancellationToken ct)
        {
            if (AccessReadUnavailable) throw new DeletionDependencyUnavailableException();
            return Task.FromResult(_blocked.Contains((environmentId, subject)));
        }
        public Task<DeletionEffectEvidence> RegisterRestoreExclusionAsync(DeletionInvocation call, CancellationToken ct)
        {
            Apply(call, () =>
            {
                Assert.True(AccessBlocked);
                if (_operations.Add(call.OperationId))
                {
                    Exclusions.Add((call.Target.EnvironmentId, call.Target.Fingerprint));
                    RestoreRegistered = true; RestoreWrites++; Applied++; context.Events.Add("restore.persist");
                }
            });
            return Task.FromResult(new DeletionEffectEvidence(call.Target, true));
        }
        public Task<bool> IsExcludedAsync(string environmentId, string fingerprint, CancellationToken ct)
        {
            if (RestoreReadUnavailable) throw new DeletionDependencyUnavailableException();
            context.Events.Add("restore.confirm");
            return Task.FromResult(!HideRestoreConfirmation && Exclusions.Contains((environmentId, fingerprint)));
        }
        public async Task<DeletionSafetyEvidence> CheckSafetyAsync(DeletionInvocation call, CancellationToken ct) =>
            new(call.Target, context.Journal.IsOwner(call, context.Clock.Now),
                _blocked.Contains((call.Target.EnvironmentId, call.Target.Subject)),
                await IsExcludedAsync(call.Target.EnvironmentId, call.Target.Fingerprint, ct));
        public Task<DeletionEffectEvidence> EraseApprovedDataAsync(DeletionInvocation call, CancellationToken ct)
        {
            EraseAttempts++;
            Apply(call, () =>
            {
                Assert.True(AccessBlocked); Assert.True(RestoreRegistered);
                if (_operations.Add(call.OperationId)) { Rows.RemoveAll(x => x.User == call.Target.Subject); Applied++; Erasures++; context.Events.Add("erase"); }
            });
            return Task.FromResult(new DeletionEffectEvidence(call.Target, true));
        }
        public Task<DeletionEffectEvidence> InvalidateSessionsAsync(DeletionInvocation call, CancellationToken ct)
        {
            Apply(call, () =>
            {
                Assert.True(context.Provider.Absent);
                if (_operations.Add(call.OperationId)) { SessionsInvalid = true; Applied++; context.Events.Add("sessions"); }
            });
            return Task.FromResult(new DeletionEffectEvidence(call.Target, true));
        }
        public Task<DeletionVerification> VerifyAsync(DeletionInvocation call, CancellationToken ct)
        {
            DeletionVerification? result = null;
            Apply(call, () =>
            {
                context.Events.Add("verify");
                result = new(call.Target,
                    VerificationFailure != "app" && !Rows.Any(x => x.User == call.Target.Subject),
                    VerificationFailure != "provider" && context.Provider.Absent,
                    VerificationFailure != "sessions" && SessionsInvalid,
                    VerificationFailure != "third-party" && Rows.Any(x => x.User == "bob" && x.Value == 999),
                    VerificationFailure != "restore" && RestoreRegistered);
            });
            return Task.FromResult(result!);
        }
    }
    private sealed class Provider(Context context) : IDeletionIdentityProvider
    {
        public bool Absent, LoseResponseOnce, WrongSubject, ExpireBeforeDelete;
        public int Attempts, Deletions;
        public List<string> Operations = [];
        public Task<bool> ReadyForScopeAsync(DeletionTarget target, CancellationToken ct) => Task.FromResult(target.EnvironmentId == "memory-only");
        public Task<DeletionEffectEvidence> DeleteAndConfirmAsync(DeletionInvocation call, CancellationToken ct)
        {
            if (ExpireBeforeDelete) { context.Clock.Now += TimeSpan.FromMinutes(2); ExpireBeforeDelete = false; }
            context.Journal.Apply(call, context.Clock.Now, () =>
            {
                Assert.True(context.Effects.AccessBlocked); Assert.True(context.Effects.RestoreRegistered);
                Attempts++; Operations.Add(call.OperationId);
                if (!Absent) { Absent = true; Deletions++; context.Events.Add("provider.delete"); }
            });
            if (LoseResponseOnce) { LoseResponseOnce = false; throw new DeletionDependencyUnavailableException(); }
            return Task.FromResult(new DeletionEffectEvidence(WrongSubject ? call.Target with { Subject = "bob" } : call.Target, true));
        }
    }
}