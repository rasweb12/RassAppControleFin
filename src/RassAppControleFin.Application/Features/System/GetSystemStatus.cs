using MediatR;
using RassAppControleFin.SharedKernel.Results;

namespace RassAppControleFin.Application.Features.System;

public sealed record FoundationInfo(string Name, string Version, string Stage);
public sealed record SystemReleaseInfo(string Version, string Environment);
public sealed record GetSystemStatusQuery : IRequest<Result<FoundationInfo>>;

public sealed class GetSystemStatusHandler(SystemReleaseInfo release) : IRequestHandler<GetSystemStatusQuery, Result<FoundationInfo>>
{
    public Task<Result<FoundationInfo>> Handle(GetSystemStatusQuery request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Result<FoundationInfo>.Success(
            new("RassAppControleFin", release.Version, release.Environment)));
    }
}
