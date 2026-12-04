using Microsoft.EntityFrameworkCore;
using RassAppControleFin.Application.Features.Finance;
using RassAppControleFin.Domain.Entities.Finance;
using RassAppControleFin.SharedKernel.Results;
namespace RassAppControleFin.Infrastructure.Persistence;

public sealed partial class FinanceReadStore : IAccountStatementReadStore
{
    public Task<Result<AccountStatementView?>> StatementAsync(AccountStatementQuery q, CancellationToken ct)
        => ReadOptional<AccountStatementView>(async () =>
    {
        // ReadOptional uses the existing repeatable-read tenant/user transaction.
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == q.AccountId, ct);
        if (account is null) return null;
        var ledger = await db.Set<LedgerEntry>().AsNoTracking().Where(x => x.AccountId == account.Id).ToListAsync(ct);
        var transactions = await db.Transactions.AsNoTracking().Where(x => x.AccountId == account.Id).ToListAsync(ct);
        var transfers = await db.Transfers.AsNoTracking().Where(x => x.SourceAccountId == account.Id || x.DestinationAccountId == account.Id).ToListAsync(ct);
        var payments = await db.Set<CardMovementRow>().AsNoTracking().Where(x => x.AccountId == account.Id && x.Kind == "Payment").ToListAsync(ct);
        var categoryIds = transactions.Select(x => x.CategoryId).Distinct().ToArray();
        var categories = await db.Categories.AsNoTracking().Where(x => categoryIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        TransactionView View(FinancialTransaction t) => new(t.Id, t.AccountId, t.CategoryId, t.Amount, t.Currency,
            t.Flow.ToString(), t.Status.ToString(), t.OccurredAt, t.Description, t.Version);
        var transactionMap = transactions.ToDictionary(x => x.Id);
        var transferMap = transfers.ToDictionary(x => x.Id);
        var paymentMap = payments.ToDictionary(x => x.Id);
        var rows = ledger.Select(row =>
        {
            transactionMap.TryGetValue(row.ResourceId, out var t);
            transferMap.TryGetValue(row.ResourceId, out var transfer);
            paymentMap.TryGetValue(row.ResourceId, out var payment);
            TransactionView? related = t is not null ? View(t)
                : transfer is null ? null : new(transfer.Id, transfer.SourceAccountId, Guid.Empty, transfer.Amount,
                    transfer.Currency, "Transfer", transfer.Status, transfer.OccurredAt, transfer.Description, transfer.Version,
                    "Transfer", transfer.SourceAccountId, transfer.DestinationAccountId);
            return new StatementSource(row.Id, row.ResourceId, row.Kind, row.Delta, row.CreatedAt,
                t?.OccurredAt ?? transfer?.OccurredAt ?? payment?.OccurredAt,
                t?.Description ?? transfer?.Description ?? payment?.Description ?? (row.Kind == "Opening" ? "Saldo de abertura" : row.Kind),
                t is not null ? categories.GetValueOrDefault(t.CategoryId) : null, related);
        });
        var view = new AccountView(account.Id, account.Name, account.Currency, account.Balance, account.OverdraftLimit,
            account.Type.ToString(), account.Subtype, account.Institution, account.IncludeInNetWorth, account.Version, account.IsArchived);
        return AccountStatementProjection.Build(view, rows, transactions.Where(x => x.Status == TransactionStatus.Pending).Select(View).ToArray(), q);
    }, ct);
}
