using MediatR;
using RassAppControleFin.Api.Http;
using RassAppControleFin.Application.Features.Finance;
using RassAppControleFin.Contracts;
using RassAppControleFin.Security;
using RassAppControleFin.SharedKernel.Results;
namespace RassAppControleFin.Api.Finance;

public static partial class FinanceEndpoints
{
    private static void MapAccountStatement(RouteGroupBuilder finance)
    {
        finance.MapGet("/accounts/{id:guid}/statement", async (Guid id, DateTimeOffset from, DateTimeOffset to,
            string? search, string? kind, int? page, int? pageSize, ISender sender, HttpContext http, CancellationToken ct) =>
        {
            var result = await sender.Send(new AccountStatementQuery(id, from, to, search, kind, page ?? 1, pageSize ?? 30), ct);
            if (!result.IsSuccess) return Result<AccountStatementDto>.Failure(result.Error!).ToHttp(http);
            var s = result.Value;
            TransactionDto Transaction(TransactionView t) => new(t.Id,t.AccountId,t.CategoryId,t.Amount,t.Currency,t.Flow,t.Status,t.OccurredAt,t.Description,t.Version,t.EntryType,t.SourceAccountId,t.DestinationAccountId);
            var a = s.Account;
            return Result<AccountStatementDto>.Success(new(
                new(a.Id,a.Name,a.Currency,a.Balance,a.OverdraftLimit,a.AccountType,a.Subtype,a.Institution,a.IncludeInNetWorth,a.Version,a.IsArchived),
                s.From,s.To,s.OpeningBalance,s.ClosingBalance,s.LedgerBalance,s.IsReconciled,
                new(s.Totals.Income,s.Totals.Expense,s.Totals.Inflows,s.Totals.Outflows,s.Totals.OpeningEntries,s.Totals.CardPayments),
                s.FilteredInflows,s.FilteredOutflows,
                new(s.Entries.Items.Select(x=>new StatementEntryDto(x.Id,x.ResourceId,x.Kind,x.Delta,x.BookedAt,x.OperationAt,x.Description,x.Category,x.BalanceAfter,
                    x.Transaction is null ? null : Transaction(x.Transaction))).ToArray(),s.Entries.Total,s.Entries.PageNumber,s.Entries.PageSize),
                s.History.Select(x=>new StatementHistoryPointDto(x.BookedAt,x.Balance)).ToArray(),
                s.Pending.Select(Transaction).ToArray())).ToHttp(http);
        }).RequireAuthorization(Permissions.AccountsRead).RequireAuthorization(Permissions.TransactionsRead);
    }
}
