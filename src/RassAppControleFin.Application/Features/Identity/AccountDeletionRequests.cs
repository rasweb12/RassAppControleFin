using MediatR;
using RassAppControleFin.Application.Abstractions.Identity;
using RassAppControleFin.Security;
using RassAppControleFin.SharedKernel.Results;

namespace RassAppControleFin.Application.Features.Identity;

public sealed record RequestAccountDeletionCommand(string Confirmation) : IRequest<Result<AccountDeletionRequestInfo>>;
public sealed record GetAccountDeletionRequestQuery : IRequest<Result<AccountDeletionRequestInfo?>>;

public sealed class AccountDeletionRequestHandlers(IAccountDeletionRequestStore store, IUserContext user) :
    IRequestHandler<RequestAccountDeletionCommand, Result<AccountDeletionRequestInfo>>,
    IRequestHandler<GetAccountDeletionRequestQuery, Result<AccountDeletionRequestInfo?>>
{
    private string? Subject => user.IsAuthenticated && !string.IsNullOrWhiteSpace(user.Subject)
        && user.Subject.Length <= 256 ? user.Subject : null;
    private static Error Denied => new("IDENTITY_REQUIRED", "Autenticação necessária.", ErrorType.Unauthorized);

    public Task<Result<AccountDeletionRequestInfo>> Handle(RequestAccountDeletionCommand command, CancellationToken ct)
    {
        var subject = Subject;
        if (subject is null) return Task.FromResult(Result<AccountDeletionRequestInfo>.Failure(Denied));
        if (command.Confirmation != "EXCLUIR")
            return Task.FromResult(Result<AccountDeletionRequestInfo>.Failure(new(
                "DELETION_CONFIRMATION_REQUIRED", "Confirme a solicitação digitando EXCLUIR.", ErrorType.Validation)));
        return store.RequestAsync(subject, ct);
    }
    public Task<Result<AccountDeletionRequestInfo?>> Handle(GetAccountDeletionRequestQuery command, CancellationToken ct)
    {
        var subject = Subject;
        return subject is null ? Task.FromResult(Result<AccountDeletionRequestInfo?>.Failure(Denied))
            : store.CurrentAsync(subject, ct);
    }
}
