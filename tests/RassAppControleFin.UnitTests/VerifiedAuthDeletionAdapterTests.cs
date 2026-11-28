using RassAppControleFin.Application.Privacy;
using Xunit;
namespace RassAppControleFin.UnitTests;

public sealed class VerifiedAuthDeletionAdapterTests
{
    private static readonly DeletionTarget Target = new(Guid.NewGuid(), "memory-only", "synthetic-subject", new string('A', 64), "synthetic-policy");
    private static DeletionInvocation Call => new(Target, DeletionPhase.IdentityDeleted, "synthetic-operation", 1, Guid.NewGuid(), 0);
    [Theory]
    [InlineData(ProviderRemovalStatus.Deleted)]
    [InlineData(ProviderRemovalStatus.AlreadyAbsent)]
    public async Task Provider_success_requires_independent_absence_confirmation(ProviderRemovalStatus status)
    {
        var fake = new Transport { Status = status };
        var adapter = new VerifiedAuthDeletionAdapter(fake);
        Assert.False((await adapter.DeleteAndConfirmAsync(Call, default)).Confirmed);
        fake.Absent = true;
        Assert.True((await adapter.DeleteAndConfirmAsync(Call, default)).Confirmed);
        Assert.Equal(2, fake.Confirmations);
    }
    [Theory]
    [InlineData(ProviderRemovalStatus.Unavailable)]
    [InlineData(ProviderRemovalStatus.Rejected)]
    public async Task Failed_removal_cannot_be_accepted(ProviderRemovalStatus status)
    {
        var fake = new Transport { Status = status, Absent = true };
        Assert.False((await new VerifiedAuthDeletionAdapter(fake).DeleteAndConfirmAsync(Call, default)).Confirmed);
        Assert.Equal(0, fake.Confirmations);
    }
    [Fact]
    public async Task Unsupported_scope_or_wrong_step_never_calls_the_provider()
    {
        var fake = new Transport(); var adapter = new VerifiedAuthDeletionAdapter(fake);
        Assert.False(await adapter.ReadyForScopeAsync(Target with { EnvironmentId = "other" }, default));
        await Assert.ThrowsAsync<DeletionDependencyUnavailableException>(() => adapter.DeleteAndConfirmAsync(Call with { Target = Target with { EnvironmentId = "other" } }, default));
        await Assert.ThrowsAsync<DeletionDependencyUnavailableException>(() => adapter.DeleteAndConfirmAsync(Call with { Step = DeletionPhase.DataErased }, default));
        Assert.Equal(0, fake.Removals);
    }
    [Fact]
    public async Task Confirmation_for_another_identity_is_rejected()
    {
        var fake = new Transport { Absent = true, WrongSubject = true };
        Assert.False((await new VerifiedAuthDeletionAdapter(fake).DeleteAndConfirmAsync(Call, default)).Confirmed);
    }
    [Fact]
    public void Checkpoint_cannot_change_identity_policy_or_skip_steps()
    {
        var now = new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
        var current = new DeletionJob(Target.RequestId, Target.EnvironmentId, Target.Subject, Target.Fingerprint,
            Target.PolicyId, DeletionPhase.Pending, DeletionStatus.Pending, 0, now, now);
        var next = current with { Phase = DeletionPhase.AccessBlocked, Revision = 1 };
        DeletionCheckpointCodec.ValidateTransition(current, next);
        foreach (var invalid in new[] { next with { Subject = "other" }, next with { PolicyId = "other" },
            next with { EnvironmentId = "other" }, next with { Phase = DeletionPhase.DataErased }, next with { Revision = 2 } })
            Assert.Throws<InvalidOperationException>(() => DeletionCheckpointCodec.ValidateTransition(current, invalid));
    }
    [Fact]
    public async Task Lost_ownership_prevents_provider_dispatch()
    {
        var fake = new Transport { Owned = false };
        await Assert.ThrowsAsync<DeletionLeaseLostException>(() => new VerifiedAuthDeletionAdapter(fake).DeleteAndConfirmAsync(Call, default));
        Assert.Equal(0, fake.Removals); Assert.Equal(0, fake.Confirmations);
    }
    [Fact]
    public async Task Missing_fencing_credentials_cannot_dispatch_provider_removal()
    {
        var fake = new Transport();
        await Assert.ThrowsAsync<DeletionLeaseLostException>(() => new VerifiedAuthDeletionAdapter(fake).DeleteAndConfirmAsync(Call with { LeaseId = Guid.Empty }, default));
        Assert.Equal(0, fake.Removals);
    }
    [Fact]
    public void Legacy_or_unknown_checkpoint_formats_are_rejected_instead_of_reinterpreting_phase_numbers()
    {
        var now = new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
        var job = new DeletionJob(Target.RequestId, Target.EnvironmentId, Target.Subject, Target.Fingerprint,
            Target.PolicyId, DeletionPhase.Pending, DeletionStatus.Pending, 0, now, now);
        var json = System.Text.Json.Nodes.JsonNode.Parse(DeletionCheckpointCodec.Serialize(job))!.AsObject();
        json.Remove(nameof(DeletionJob.FormatVersion));
        Assert.Throws<InvalidOperationException>(() => DeletionCheckpointCodec.Deserialize(json.ToJsonString()));
        json[nameof(DeletionJob.FormatVersion)] = 99;
        Assert.Throws<InvalidOperationException>(() => DeletionCheckpointCodec.Deserialize(json.ToJsonString()));
    }
    private sealed class Transport : IVerifiedIdentityDeletionTransport
    {
        public ProviderRemovalStatus Status = ProviderRemovalStatus.Deleted;
        public bool Absent, WrongSubject;
        public bool Owned = true;
        public Task<bool> OwnsInvocationAsync(DeletionInvocation invocation, CancellationToken ct) => Task.FromResult(Owned);
        public int Removals, Confirmations;
        public bool SupportsEnvironment(string environmentId) => environmentId == "memory-only";
        public Task<ProviderRemovalStatus> RemoveAsync(DeletionInvocation call, CancellationToken ct)
        { Removals++; return Task.FromResult(Status); }
        public Task<DeletionEffectEvidence> ConfirmAbsentAsync(DeletionTarget target, CancellationToken ct)
        { Confirmations++; return Task.FromResult(new DeletionEffectEvidence(WrongSubject ? target with { Subject = "other" } : target, Absent)); }
    }
}