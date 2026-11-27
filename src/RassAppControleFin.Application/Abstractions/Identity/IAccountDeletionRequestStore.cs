using RassAppControleFin.SharedKernel.Results;

namespace RassAppControleFin.Application.Abstractions.Identity;

public sealed record AccountDeletionRequestInfo(Guid RequestId, string Status, DateTimeOffset RequestedAt);

// Registers a request only. Actual erasure requires a separately reviewed process.
public interface IAccountDeletionRequestStore
{
    Task<Result<AccountDeletionRequestInfo?>> CurrentAsync(string subject, CancellationToken ct);
    Task<Result<AccountDeletionRequestInfo>> RequestAsync(string subject, CancellationToken ct);
}
