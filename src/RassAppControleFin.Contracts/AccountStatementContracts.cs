namespace RassAppControleFin.Contracts;
public sealed record AccountStatementDto(AccountDto Account, DateTimeOffset From, DateTimeOffset To,
    decimal OpeningBalance, decimal ClosingBalance, decimal LedgerBalance, bool IsReconciled,
    StatementTotalsDto Totals, decimal FilteredInflows, decimal FilteredOutflows, PageDto<StatementEntryDto> Entries,
    IReadOnlyList<StatementHistoryPointDto> History, IReadOnlyList<TransactionDto> Pending);
public sealed record StatementTotalsDto(decimal Income, decimal Expense, decimal Inflows, decimal Outflows, decimal OpeningEntries, decimal CardPayments);
public sealed record StatementHistoryPointDto(DateTimeOffset BookedAt, decimal Balance);
public sealed record StatementEntryDto(Guid Id, Guid ResourceId, string Kind, decimal Delta, DateTimeOffset BookedAt,
    DateTimeOffset? OperationAt, string Description, string? Category, decimal BalanceAfter, TransactionDto? Transaction);
