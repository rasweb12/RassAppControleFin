using System.Collections.Concurrent;
using System.Text.Json;
using RassAppControleFin.Application.Abstractions.Identity;
using RassAppControleFin.Application.Features.Identity;
using RassAppControleFin.Security;
using RassAppControleFin.SharedKernel.Results;
using Xunit;

namespace RassAppControleFin.UnitTests;

public sealed class AccountDeletionRequestTests
{
    [Theory]
    [InlineData(false, "alice", "EXCLUIR", "IDENTITY_REQUIRED")]
    [InlineData(true, "", "EXCLUIR", "IDENTITY_REQUIRED")]
    [InlineData(true, "alice", "", "DELETION_CONFIRMATION_REQUIRED")]
    [InlineData(true, "alice", "excluir", "DELETION_CONFIRMATION_REQUIRED")]
    public async Task Invalid_request_cannot_reach_persistence(bool authenticated, string subject, string confirmation, string code)
    {
        var store = new Store();
        var handler = new AccountDeletionRequestHandlers(store, new User(authenticated, subject));
        Assert.Equal(code, (await handler.Handle(new RequestAccountDeletionCommand(confirmation), default)).Error?.Code);
        Assert.Empty(store.Requests);
        Assert.Equal(0, store.Calls);
    }
    [Fact]
    public async Task Request_and_query_are_scoped_to_authenticated_subject_and_remain_pending()
    {
        var store = new Store();
        var alice = new AccountDeletionRequestHandlers(store, new User(true, "alice"));
        var bob = new AccountDeletionRequestHandlers(store, new User(true, "bob"));
        Assert.Null((await alice.Handle(new GetAccountDeletionRequestQuery(), default)).Value);
        var first = await alice.Handle(new RequestAccountDeletionCommand("EXCLUIR"), default);
        Assert.True(first.IsSuccess);
        Assert.Equal("Pending", first.Value.Status);
        Assert.NotEqual(Guid.Empty, first.Value.RequestId);
        Assert.Equal(first.Value, (await alice.Handle(new RequestAccountDeletionCommand("EXCLUIR"), default)).Value);
        Assert.Equal(first.Value, (await alice.Handle(new GetAccountDeletionRequestQuery(), default)).Value);
        Assert.Null((await bob.Handle(new GetAccountDeletionRequestQuery(), default)).Value);
        Assert.NotEqual(first.Value.RequestId, (await bob.Handle(new RequestAccountDeletionCommand("EXCLUIR"), default)).Value.RequestId);
        Assert.Equal(2, store.Requests.Count);
        Assert.DoesNotContain("alice", JsonSerializer.Serialize(first.Value));
    }
    [Fact]
    public async Task Repeated_requests_return_one_pending_protocol_per_identity()
    {
        var store = new Store();
        var handler = new AccountDeletionRequestHandlers(store, new User(true, "alice"));
        var results = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => handler.Handle(new RequestAccountDeletionCommand("EXCLUIR"), default)));
        Assert.Single(results.Select(x => x.Value.RequestId).Distinct());
        Assert.Single(store.Requests);
    }
    [Fact]
    public async Task Unauthenticated_query_cannot_read_protocols()
    {
        var store = new Store();
        var handler = new AccountDeletionRequestHandlers(store, new User(false, "alice"));
        Assert.Equal("IDENTITY_REQUIRED", (await handler.Handle(new GetAccountDeletionRequestQuery(), default)).Error?.Code);
        Assert.Equal(0, store.Calls);
    }
    [Fact]
    public async Task Storage_failure_never_reports_a_successful_deletion_or_request()
    {
        var handler = new AccountDeletionRequestHandlers(new FailingStore(), new User(true, "alice"));
        var result = await handler.Handle(new RequestAccountDeletionCommand("EXCLUIR"), default);
        Assert.False(result.IsSuccess);
        Assert.Equal("STORAGE_UNAVAILABLE", result.Error?.Code);
    }
    private sealed record User(bool IsAuthenticated, string? Subject) : IUserContext
    {
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>();
    }
    private sealed class Store : IAccountDeletionRequestStore
    {
        public ConcurrentDictionary<string, AccountDeletionRequestInfo> Requests { get; } = new();
        public int Calls;
        public Task<Result<AccountDeletionRequestInfo?>> CurrentAsync(string subject, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(Result<AccountDeletionRequestInfo?>.SuccessOptional(Requests.GetValueOrDefault(subject)));
        }
        public Task<Result<AccountDeletionRequestInfo>> RequestAsync(string subject, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(Result<AccountDeletionRequestInfo>.Success(Requests.GetOrAdd(subject,
                _ => new(Guid.NewGuid(), "Pending", DateTimeOffset.UtcNow))));
        }
    }
    private sealed class FailingStore : IAccountDeletionRequestStore
    {
        private static Error Error => new("STORAGE_UNAVAILABLE", "Indisponível.", ErrorType.Infrastructure);
        public Task<Result<AccountDeletionRequestInfo?>> CurrentAsync(string subject, CancellationToken ct)
            => Task.FromResult(Result<AccountDeletionRequestInfo?>.Failure(Error));
        public Task<Result<AccountDeletionRequestInfo>> RequestAsync(string subject, CancellationToken ct)
            => Task.FromResult(Result<AccountDeletionRequestInfo>.Failure(Error));
    }
}
