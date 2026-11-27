using MediatR;
using RassAppControleFin.Api.Http;
using RassAppControleFin.Application.Abstractions.Identity;
using RassAppControleFin.Application.Features.Identity;
using RassAppControleFin.Contracts;

namespace RassAppControleFin.Api.Identity;

public static class AccountDeletionRequestEndpoints
{
    public static void MapAccountDeletionRequests(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/account/deletion-request")
            .RequireAuthorization().RequireRateLimiting("auth");
        group.MapGet("", async (ISender sender, HttpContext http, CancellationToken ct) =>
            (await sender.Send(new GetAccountDeletionRequestQuery(), ct)).ToHttp(http));
        group.MapPost("", async (RequestAccountDeletionCommand input, ISender sender, HttpContext http, CancellationToken ct) =>
        {
            var result = await sender.Send(input, ct);
            return result.IsSuccess
                ? Results.Json(new ApiResponse<AccountDeletionRequestInfo>(true, result.Value, null,
                    new(http.TraceIdentifier)), statusCode: StatusCodes.Status202Accepted)
                : result.ToHttp(http);
        });
    }
}
