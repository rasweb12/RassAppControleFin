using FluentValidation;
using MediatR;
using RassAppControleFin.Security;
using RassAppControleFin.SharedKernel.Results;
namespace RassAppControleFin.Application.Features.Finance;

public sealed record AccountStatementQuery(Guid AccountId, DateTimeOffset From, DateTimeOffset To,
    string? Search = null, string? Kind = null, int Page = 1, int PageSize = 30)
    : IRequest<Result<AccountStatementView>>;
public sealed class AccountStatementValidator : AbstractValidator<AccountStatementQuery>
{
    public AccountStatementValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty();
        RuleFor(x => x.From).Must(x => x.Offset == TimeSpan.Zero);
        RuleFor(x => x.To).Must(x => x.Offset == TimeSpan.Zero);
        RuleFor(x => x).Must(x => x.From < x.To);
        RuleFor(x => x.Search).MaximumLength(120);
        RuleFor(x => x.Kind).Must(x => x is null or "Opening" or "Transaction" or "Transfer" or "Adjustment" or "Reversal" or "CardPayment" or "Pending" or "Income" or "Expense");
        RuleFor(x => x.Page).InclusiveBetween(1, 10000);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}
public interface IAccountStatementReadStore
{
    Task<Result<AccountStatementView?>> StatementAsync(AccountStatementQuery query, CancellationToken ct);
}
public sealed class AccountStatementHandler(IAccountStatementReadStore store, IUserContext user)
    : IRequestHandler<AccountStatementQuery, Result<AccountStatementView>>
{
    public async Task<Result<AccountStatementView>> Handle(AccountStatementQuery query, CancellationToken ct)
    {
        if (!user.IsAuthenticated || !user.Permissions.Contains(Permissions.AccountsRead)
            || !user.Permissions.Contains(Permissions.TransactionsRead))
            return Result<AccountStatementView>.Failure(new("FINANCE_FORBIDDEN", "Consulta não autorizada.", ErrorType.Forbidden));
        var result = await store.StatementAsync(query, ct);
        return !result.IsSuccess ? Result<AccountStatementView>.Failure(result.Error!)
            : result.Value is null ? Result<AccountStatementView>.Failure(new("RESOURCE_NOT_FOUND", "Conta não encontrada.", ErrorType.NotFound))
            : Result<AccountStatementView>.Success(result.Value);
    }
}
public sealed record StatementSource(Guid Id, Guid ResourceId, string Kind, decimal Delta,
    DateTimeOffset BookedAt, DateTimeOffset? OperationAt, string Description, string? Category,
    TransactionView? Transaction);
public sealed record StatementEntry(Guid Id, Guid ResourceId, string Kind, decimal Delta,
    DateTimeOffset BookedAt, DateTimeOffset? OperationAt, string Description, string? Category,
    decimal BalanceAfter, TransactionView? Transaction);
public sealed record StatementHistoryPoint(DateTimeOffset BookedAt, decimal Balance);
public sealed record StatementTotals(decimal Income, decimal Expense, decimal Inflows, decimal Outflows,
    decimal OpeningEntries, decimal CardPayments);
public sealed record AccountStatementView(AccountView Account, DateTimeOffset From, DateTimeOffset To,
    decimal OpeningBalance, decimal ClosingBalance, decimal LedgerBalance, bool IsReconciled,
    StatementTotals Totals, decimal FilteredInflows, decimal FilteredOutflows, Page<StatementEntry> Entries,
    IReadOnlyList<StatementHistoryPoint> History, IReadOnlyList<TransactionView> Pending);

/// <summary>Read projection of authoritative ledger deltas, never an alternative posting engine.</summary>
public static class AccountStatementProjection
{
    public static AccountStatementView Build(AccountView account, IEnumerable<StatementSource> source,
        IReadOnlyList<TransactionView> pending, AccountStatementQuery query)
    {
        decimal balance = 0, opening = 0, closing = 0;
        var period = new List<StatementEntry>();
        foreach (var row in source.OrderBy(x => x.BookedAt).ThenBy(x => x.Id))
        {
            balance += row.Delta;
            if (row.BookedAt < query.From) opening = balance;
            if (row.BookedAt < query.To) closing = balance;
            if (row.BookedAt >= query.From && row.BookedAt < query.To)
                period.Add(new(row.Id, row.ResourceId, row.Kind, row.Delta, row.BookedAt, row.OperationAt,
                    row.Description, row.Category, balance, row.Transaction));
        }
        var financial = period.Where(x => x.Kind is "Transaction" or "Adjustment" or "Reversal").ToArray();
        var totals = new StatementTotals(
            financial.Where(x => x.Transaction?.Flow == "Income").Sum(x => x.Delta),
            -financial.Where(x => x.Transaction?.Flow == "Expense").Sum(x => x.Delta),
            period.Where(x => x.Kind != "Opening" && x.Delta > 0).Sum(x => x.Delta),
            -period.Where(x => x.Kind != "Opening" && x.Delta < 0).Sum(x => x.Delta),
            period.Where(x => x.Kind == "Opening").Sum(x => x.Delta),
            -period.Where(x => x.Kind == "CardPayment").Sum(x => x.Delta));
        bool Search(string text) => string.IsNullOrWhiteSpace(query.Search) || text.Contains(query.Search.Trim(), StringComparison.OrdinalIgnoreCase);
        var filtered = period.Where(x => (query.Kind switch { "Income" => x.Transaction?.Flow == "Income", "Expense" => x.Transaction?.Flow == "Expense", _ => query.Kind is null || x.Kind == query.Kind }) && Search(x.Description))
            .OrderByDescending(x => x.BookedAt).ThenBy(x => x.Id).ToArray();
        return new(account, query.From, query.To, opening, closing, balance, balance == account.Balance, totals,
            filtered.Where(x => x.Kind != "Opening" && x.Delta > 0).Sum(x => x.Delta),
            -filtered.Where(x => x.Kind != "Opening" && x.Delta < 0).Sum(x => x.Delta),
            new(filtered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToArray(), filtered.Length, query.Page, query.PageSize),
            period.Select(x => new StatementHistoryPoint(x.BookedAt, x.BalanceAfter)).ToArray(),
            pending.Where(x => x.AccountId == account.Id && x.Currency == account.Currency && x.Status == "Pending"
                && x.OccurredAt >= query.From && x.OccurredAt < query.To && Search(x.Description)
                && (query.Kind is null or "Pending" || query.Kind == x.Flow)).OrderBy(x => x.OccurredAt).ThenBy(x => x.Id).ToArray());
    }
}
