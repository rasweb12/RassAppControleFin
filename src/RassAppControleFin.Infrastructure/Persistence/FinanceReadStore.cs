using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RassAppControleFin.Application.Abstractions.Persistence;
using RassAppControleFin.Application.Features.Finance;
using RassAppControleFin.Domain.Entities.Finance;
using RassAppControleFin.SharedKernel.Results;

namespace RassAppControleFin.Infrastructure.Persistence;

public sealed partial class FinanceReadStore(AppDbContext db, FinanceUnitFactory factory,
    ILogger<FinanceReadStore> logger) : IFinanceReadStore, IFinanceAiReadStore
{
    private async Task<Result<T>> Read<T>(Func<Task<T>> query, CancellationToken ct)
    {
        var opened = await factory.BeginAsync(ct, true);
        if (!opened.IsSuccess) return Result<T>.Failure(opened.Error!);
        await using var scope = opened.Value;
        return Result<T>.Success(await query());
    }
    private async Task<Result<T?>> ReadOptional<T>(Func<Task<T?>> query, CancellationToken ct) where T : class
    {
        var opened = await factory.BeginAsync(ct, true);
        if (!opened.IsSuccess) return Result<T?>.Failure(opened.Error!);
        await using var scope = opened.Value;
        return Result<T?>.SuccessOptional(await query());
    }
    private static async Task<Page<T>> PageAsync<T>(IQueryable<T> query, int page, int size, CancellationToken ct)
        => new(await query.Skip((page - 1) * size).Take(size).ToListAsync(ct), await query.CountAsync(ct), page, size);
    public Task<Result<Page<AccountView>>> AccountsAsync(ListAccountsQuery q, CancellationToken ct) => Read(() => PageAsync(
        db.Accounts.AsNoTracking().OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => new AccountView(x.Id, x.Name, x.Currency, x.Balance, x.OverdraftLimit, x.Type.ToString(),
                x.Subtype, x.Institution, x.IncludeInNetWorth, x.Version, x.IsArchived)), q.Page, q.PageSize, ct), ct);
    public Task<Result<Page<CategoryView>>> CategoriesAsync(ListCategoriesQuery q, CancellationToken ct) => Read(() => PageAsync(
        db.Categories.AsNoTracking().OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => new CategoryView(x.Id, x.Name, x.Flow.ToString(), x.Version, x.IsArchived)), q.Page, q.PageSize, ct), ct);
    public Task<Result<Page<CardView>>> CardsAsync(ListCardsQuery q, CancellationToken ct) => Read(() => PageAsync(
        db.CreditCards.AsNoTracking().OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => new CardView(x.Id, x.Name, x.Currency, x.Limit, x.Outstanding, x.Institution, x.Brand,
                x.PreferredPaymentAccountId, x.AccentColor, x.ClosingDay, x.DueDay, x.Version, x.IsArchived,
                db.CreditCardInvoices.Where(i=>i.CardId==x.Id).Sum(i=>(decimal?)(i.ChargesAmount-i.ChargesPaidAmount)) ?? 0m)), q.Page, q.PageSize, ct), ct);
    public Task<Result<Page<TransferView>>> TransfersAsync(ListTransfersQuery q, CancellationToken ct) => Read(() => PageAsync(
        db.Transfers.AsNoTracking().OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id)
            .Select(x => new TransferView(x.Id, x.SourceAccountId, x.DestinationAccountId, x.Amount, x.Currency, x.OccurredAt, x.Description, x.Status)),
        q.Page, q.PageSize, ct), ct);
    public Task<Result<Page<CardMovementView>>> CardMovementsAsync(ListCardMovementsQuery q, CancellationToken ct) => Read(() => PageAsync(
        db.Set<CardMovementRow>().AsNoTracking().Where(x => x.CardId == q.CardId).OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id)
            .Select(x => new CardMovementView(x.Id, x.CardId, x.AccountId, x.CategoryId, x.Amount, x.Currency, x.Kind, x.OccurredAt, x.Description)),
        q.Page, q.PageSize, ct), ct);
    public Task<Result<Page<CreditCardInvoiceView>>> CreditCardInvoicesAsync(ListCreditCardInvoicesQuery q, CancellationToken ct) => Read(() => PageAsync(
        db.CreditCardInvoices.AsNoTracking().Where(x => x.CardId == q.CardId).OrderByDescending(x => x.Competence).ThenBy(x => x.Id)
            .Select(x => new CreditCardInvoiceView(x.Id, x.CardId, x.Competence, x.ClosingDate, x.DueDate,
                x.TotalAmount, x.PaidAmount, x.Currency, x.Status, x.Version, x.ChargesAmount, x.ChargesPaidAmount)), q.Page, q.PageSize, ct), ct);
    public Task<Result<TransactionPage>> TransactionsAsync(ListTransactionsQuery q, CancellationToken ct) => Read(async () =>
    {
        const string operation = "finance.transactions.read";
        var stage = "filter";
        try
        {
        var rows = db.Transactions.AsNoTracking();
        var transfers = db.Transfers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var search = q.Search.Trim();
            rows = rows.Where(x => x.Description.Contains(search));
            transfers = transfers.Where(x => x.Description.Contains(search));
        }
        if (q.AccountId is { } account)
        {
            rows = rows.Where(x => x.AccountId == account);
            transfers = transfers.Where(x => x.SourceAccountId == account || x.DestinationAccountId == account);
        }
        if (q.CategoryId is { } category)
        {
            rows = rows.Where(x => x.CategoryId == category);
            transfers = transfers.Where(_ => false);
        }
        var includeTransfers = string.IsNullOrWhiteSpace(q.Flow) || string.Equals(q.Flow, "Transfer", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(q.Flow) && !includeTransfers)
        {
            if (!Enum.TryParse<FinancialFlow>(q.Flow, true, out var flow))
                return new TransactionPage(new Page<TransactionView>(Array.Empty<TransactionView>(), 0, q.Page, q.PageSize), Array.Empty<TransactionSummary>());
            rows = rows.Where(x => x.Flow == flow);
            transfers = transfers.Where(_ => false);
        }
        if (q.Status is { } status)
        {
            if (!Enum.TryParse<TransactionStatus>(status, true, out var transactionStatus))
                return new TransactionPage(new Page<TransactionView>(Array.Empty<TransactionView>(), 0, q.Page, q.PageSize), Array.Empty<TransactionSummary>());
            rows = rows.Where(x => x.Status == transactionStatus);
            transfers = transfers.Where(x => x.Status == status);
        }
        if (q.From is { } from) { rows = rows.Where(x => x.OccurredAt >= from); transfers = transfers.Where(x => x.OccurredAt >= from); }
        if (q.To is { } to) { rows = rows.Where(x => x.OccurredAt < to); transfers = transfers.Where(x => x.OccurredAt < to); }

        // Keep the database work to filtering only. PostgreSQL's translation of enum
        // formatting inside the two different projections is provider-sensitive and
        // previously made an otherwise valid empty statement list fail at runtime.
        // The unified stream is already materialized before ordering/paging, so the
        // presentation-only mapping belongs on the client side of this read model.
        stage = "financial_rows";
        var financialRows = await rows.ToListAsync(ct);
        var financialEntries = financialRows.Select(x => new TransactionView(x.Id, x.AccountId, x.CategoryId, x.Amount, x.Currency,
            x.Flow.ToString(), x.Status.ToString(), x.OccurredAt, x.Description, x.Version)).ToArray();
        stage = "transfer_rows";
        var transferRows = includeTransfers ? await transfers.ToListAsync(ct) : [];
        var transferEntries = transferRows.Select(x => new TransactionView(x.Id, x.SourceAccountId, Guid.Empty, x.Amount, x.Currency,
            "Transfer", x.Status, x.OccurredAt, x.Description, x.Version, "Transfer", x.SourceAccountId, x.DestinationAccountId)).ToArray();
        var ordered = financialEntries.Concat(transferEntries).OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id).ToArray();
        var page = new Page<TransactionView>(ordered.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToArray(), ordered.Length, q.Page, q.PageSize);
        stage = "summary";
        // This uses the same filtered source as the list above. It avoids a second
        // provider translation of enum conditional aggregates, which PostgreSQL
        // rejected at runtime for the unified read. Transfers deliberately remain
        // outside the financial totals.
        var summary = financialRows.Where(x => x.Status == TransactionStatus.Posted)
            .GroupBy(x => x.Currency)
            .OrderBy(x => x.Key)
            .Select(g => new TransactionSummary(g.Key,
                g.Where(x => x.Flow == FinancialFlow.Income).Sum(x => x.Amount),
                g.Where(x => x.Flow == FinancialFlow.Expense).Sum(x => x.Amount)))
            .ToArray();
        return new TransactionPage(page, summary);
        }
        catch (InvalidOperationException)
        {
            // The global handler deliberately withholds exception details. This
            // stage marker is safe operational telemetry: it contains no SQL,
            // user data, or request values.
            logger.LogError("Unified transaction read failed. Operation={Operation} Stage={Stage}", operation, stage);
            throw;
        }
    }, ct);
    public Task<Result<Page<BudgetView>>> BudgetsAsync(ListBudgetsQuery q, CancellationToken ct) => Read(async () =>
    {
        var now = DateTimeOffset.UtcNow;
        var budgets = db.Budgets.AsNoTracking().OrderByDescending(x => x.PeriodStart).ThenBy(x => x.Id);
        var rows = await budgets.Select(x => new BudgetView(x.Id, x.CategoryId, x.Amount,
            db.Transactions.Where(t => t.Status == TransactionStatus.Posted && t.Flow == FinancialFlow.Expense
                && t.OccurredAt >= x.PeriodStart && t.OccurredAt < x.PeriodEnd
                && (!x.CategoryId.HasValue || t.CategoryId == x.CategoryId)).Sum(t => (decimal?)t.Amount) ?? 0,
            x.Currency, x.PeriodStart, x.PeriodEnd, x.Version, x.IsArchived)).ToListAsync(ct);
        return new Page<BudgetView>(rows.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToList(), rows.Count, q.Page, q.PageSize);
    }, ct);
    public Task<Result<Page<GoalView>>> GoalsAsync(ListGoalsQuery q, CancellationToken ct) => Read(() => PageAsync(
        db.Goals.AsNoTracking().OrderBy(x => x.Status).ThenBy(x => x.TargetDate).ThenBy(x => x.Name)
            .Select(x => new GoalView(x.Id, x.Name, x.TargetAmount, x.CurrentAmount, x.Currency, x.TargetDate, x.Status, x.Version)),
        q.Page, q.PageSize, ct), ct);
    public Task<Result<Page<ExpenseReductionGoalView>>> ExpenseReductionGoalsAsync(ListExpenseReductionGoalsQuery q, CancellationToken ct) => Read(async () =>
    {
        var goals = db.ExpenseReductionGoals.AsNoTracking().OrderByDescending(x => x.PeriodStart).ThenBy(x => x.Id);
        var rows = await goals.Select(x => new ExpenseReductionGoalView(x.Id, x.CategoryId, x.ReferenceAmount, x.TargetAmount,
            db.Transactions.Where(t => t.Status == TransactionStatus.Posted && t.Flow == FinancialFlow.Expense
                && t.Currency == x.Currency && t.OccurredAt >= x.PeriodStart && t.OccurredAt < x.PeriodEnd
                && (!x.CategoryId.HasValue || t.CategoryId == x.CategoryId)).Sum(t => (decimal?)t.Amount) ?? 0,
            x.Currency, x.PeriodStart, x.PeriodEnd, x.Version, x.IsArchived)).ToListAsync(ct);
        return new Page<ExpenseReductionGoalView>(rows.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToList(), rows.Count, q.Page, q.PageSize);
    }, ct);
    public Task<Result<IReadOnlyList<ExpenseReductionOpportunityView>>> ExpenseReductionOpportunitiesAsync(ListExpenseReductionOpportunitiesQuery q, CancellationToken ct) => Read(async () =>
    {
        var (previousStart, recentStart, recentEnd) = ExpenseReductionAnalysis.Periods(q, DateTimeOffset.UtcNow);
        var rows = await (
            from transaction in db.Transactions.AsNoTracking()
            join category in db.Categories.AsNoTracking() on transaction.CategoryId equals category.Id
            where transaction.Status == TransactionStatus.Posted
                && transaction.Flow == FinancialFlow.Expense
                && transaction.OccurredAt >= previousStart
                && transaction.OccurredAt < recentEnd
            group transaction by new { category.Id, category.Name, transaction.Currency } into grouped
            select new
            {
                grouped.Key.Id,
                grouped.Key.Name,
                grouped.Key.Currency,
                Recent = grouped.Where(x => x.OccurredAt >= recentStart).Sum(x => x.Amount),
                Previous = grouped.Where(x => x.OccurredAt < recentStart).Sum(x => x.Amount)
            }).ToListAsync(ct);
        return (IReadOnlyList<ExpenseReductionOpportunityView>)rows
            .Select(x => ExpenseReductionAnalysis.Compare(x.Id, x.Name, x.Currency, x.Recent, x.Previous))
            .OrderByDescending(x => x.Increase)
            .ThenBy(x => x.Category, StringComparer.Ordinal)
            .ToList();
    }, ct);
    public Task<Result<Page<FinancialNotificationView>>> NotificationsAsync(ListNotificationsQuery q, CancellationToken ct) => Read(() => PageAsync(
        db.FinancialNotifications.AsNoTracking().OrderBy(x => x.ReadAt != null).ThenByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new FinancialNotificationView(x.Id, x.Type, x.Title, x.Message, x.CreatedAt, x.ReadAt, x.Version)),
        q.Page, q.PageSize, ct), ct);
    public Task<Result<PayYourselfFirstPlanView?>> PayYourselfFirstPlanAsync(CancellationToken ct) => ReadOptional(async () =>
    {
        var plan = await db.PayYourselfFirstPlans.AsNoTracking().SingleOrDefaultAsync(ct);
        return plan is null ? null : new PayYourselfFirstPlanView(plan.Id, plan.CurrentRate, plan.GoalRate, plan.EffectiveFrom, plan.Version);
    }, ct);
    public Task<Result<EmergencyFundPlanView?>> EmergencyFundPlanAsync(CancellationToken ct) => ReadOptional(async () =>
    {
        var plan = await db.EmergencyFundPlans.AsNoTracking().SingleOrDefaultAsync(ct);
        return plan is null ? null : new EmergencyFundPlanView(plan.Id, plan.TargetType.ToString(), plan.TargetMultiple,
            plan.TargetAmount, plan.CurrentAmount, plan.MonthlyContributionTarget, plan.Currency, plan.LiquidityRequired,
            plan.Notes, plan.Version);
    }, ct);
    public Task<Result<Page<InvestmentAssetView>>> InvestmentAssetsAsync(ListInvestmentAssetsQuery q, CancellationToken ct) => Read(() =>
    {
        var assets = db.InvestmentAssets.AsNoTracking();
        if (!q.IncludeInactive) assets = assets.Where(x => x.Active);
        return PageAsync(assets.OrderBy(x => x.Name).ThenBy(x => x.Id).Select(x => new InvestmentAssetView(x.Id, x.Name,
            x.Ticker, x.AssetClass.ToString(), x.AssetSubClass, x.AccountId, x.Issuer, x.Indexer.ToString(), x.Rate,
            x.MaturityDate, x.LiquidityType.ToString(), x.FgcProtected, x.TaxExempt, x.Active, x.Notes, x.UpdatedAt, x.Version)),
            q.Page, q.PageSize, ct);
    }, ct);
    public Task<Result<Page<InvestmentTransactionView>>> InvestmentTransactionsAsync(ListInvestmentTransactionsQuery q, CancellationToken ct) => Read(() =>
    {
        var movements = db.InvestmentTransactions.AsNoTracking();
        if (q.InvestmentAssetId is { } assetId) movements = movements.Where(x => x.InvestmentAssetId == assetId);
        return PageAsync(movements.OrderByDescending(x => x.Date).ThenBy(x => x.Id).Select(x => new InvestmentTransactionView(
            x.Id, x.InvestmentAssetId, x.Date, x.Type.ToString(), x.Quantity, x.UnitPrice, x.GrossAmount, x.Fees,
            x.Taxes, x.NetAmount, x.Currency, x.Notes, x.Version)), q.Page, q.PageSize, ct);
    }, ct);
    public Task<Result<IReadOnlyList<TargetPortfolioAllocationView>>> TargetPortfolioAsync(CancellationToken ct) => Read(async () =>
        (IReadOnlyList<TargetPortfolioAllocationView>)await db.TargetPortfolioAllocations.AsNoTracking().OrderBy(x => x.Key).ThenBy(x => x.Id)
            .Select(x => new TargetPortfolioAllocationView(x.Id, x.InvestmentAssetId, x.Key, x.AssetClass.ToString(), x.Weight, x.Version))
            .ToListAsync(ct), ct);
    public Task<Result<DashboardView>> DashboardAsync(DashboardQuery q, CancellationToken ct) => Read(async () =>
    {
        var balances = await db.Accounts.AsNoTracking().Where(x => x.IncludeInNetWorth).GroupBy(x => x.Currency)
            .Select(g => new { Currency = g.Key, NetWorth = g.Sum(x => x.Balance) }).ToListAsync(ct);
        var movements = await db.Transactions.AsNoTracking().Where(x => x.Status == TransactionStatus.Posted
            && x.OccurredAt >= q.From && x.OccurredAt < q.To).GroupBy(x => x.Currency)
            .Select(g => new { Currency = g.Key, Income = g.Sum(x => x.Flow == FinancialFlow.Income ? x.Amount : 0),
                Expense = g.Sum(x => x.Flow == FinancialFlow.Expense ? x.Amount : 0) }).ToListAsync(ct);
        var budgets = await db.Budgets.AsNoTracking().Where(x => !x.IsArchived && x.PeriodStart < q.To && x.PeriodEnd > q.From)
            .GroupBy(x => x.Currency).Select(g => new { Currency = g.Key, Amount = g.Sum(x => x.Amount) }).ToListAsync(ct);
        var activeGoals = await db.Goals.AsNoTracking().Where(x => x.Status == "Active").GroupBy(x => x.Currency)
            .Select(g => new { Currency = g.Key, Count = g.Count() }).ToListAsync(ct);
        var currencies = balances.Select(x => x.Currency).Union(movements.Select(x => x.Currency))
            .Union(budgets.Select(x => x.Currency)).Union(activeGoals.Select(x => x.Currency)).OrderBy(x => x);
        var metrics = currencies.Select(currency =>
        {
            var b = balances.SingleOrDefault(x => x.Currency == currency)?.NetWorth ?? 0;
            var m = movements.SingleOrDefault(x => x.Currency == currency);
            var income = m?.Income ?? 0; var expense = m?.Expense ?? 0;
            var budget = budgets.SingleOrDefault(x => x.Currency == currency)?.Amount ?? 0;
            var goals = activeGoals.SingleOrDefault(x => x.Currency == currency)?.Count ?? 0;
            return new DashboardMetric(currency, b, income, expense, income == 0 ? 0 : (income - expense) / income,
                budget == 0 ? 0 : expense / budget, goals);
        }).ToArray();
        return new DashboardView(q.From, q.To, metrics);
    }, ct);

    public Task<Result<FinanceAiSnapshot>> AiSnapshotAsync(FinanceAiContextQuery q, CancellationToken ct) => Read(async () =>
    {
        if (q.HistoricalMonths is < 1 or > 12 || q.ForecastMonths is < 0 or > 12)
            throw new ArgumentOutOfRangeException(nameof(q), "AI context periods must be between zero and twelve months.");

        var historicalFrom = new DateTimeOffset(q.AnchorMonth.AddMonths(1 - q.HistoricalMonths).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var historicalTo = new DateTimeOffset(q.AnchorMonth.AddMonths(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        // Pending entries in the selected month are still forecasts, never realized expenses.
        // Keep the existing following-month horizon while including the anchor month's pending rows.
        var forecastFrom = new DateTimeOffset(q.AnchorMonth.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var forecastTo = new DateTimeOffset(q.AnchorMonth.AddMonths(1 + q.ForecastMonths).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        // These monthly totals deliberately use the same Posted transaction semantics as DashboardAsync.
        // Transfers and pending rows are excluded from realized income/expense, preventing double counting.
        var realizedRows = await db.Transactions.AsNoTracking()
            .Where(x => x.Status == TransactionStatus.Posted && x.OccurredAt >= historicalFrom && x.OccurredAt < historicalTo)
            .Select(x => new { x.OccurredAt, x.Currency, x.Flow, x.Amount })
            .ToListAsync(ct);
        var realizedMonths = realizedRows.GroupBy(x => new { Month = new DateOnly(x.OccurredAt.Year, x.OccurredAt.Month, 1), x.Currency })
            .OrderBy(x => x.Key.Month).ThenBy(x => x.Key.Currency)
            .Select(x => new FinanceAiMonthlyMetric(x.Key.Month, x.Key.Currency,
                x.Where(row => row.Flow == FinancialFlow.Income).Sum(row => row.Amount),
                x.Where(row => row.Flow == FinancialFlow.Expense).Sum(row => row.Amount)))
            .ToArray();

        var categoryRows = await (
            from transaction in db.Transactions.AsNoTracking()
            join category in db.Categories.AsNoTracking() on transaction.CategoryId equals category.Id
            where transaction.Status == TransactionStatus.Posted
                  && transaction.Flow == FinancialFlow.Expense
                  && transaction.OccurredAt >= historicalFrom && transaction.OccurredAt < historicalTo
            select new { transaction.OccurredAt, transaction.Currency, category.Name, transaction.Amount })
            .ToListAsync(ct);
        var realizedCategories = categoryRows.GroupBy(x => new { Month = new DateOnly(x.OccurredAt.Year, x.OccurredAt.Month, 1), x.Currency, x.Name })
            .OrderBy(x => x.Key.Month).ThenBy(x => x.Key.Currency).ThenBy(x => x.Key.Name)
            .Select(x => new FinanceAiCategoryMetric(x.Key.Month, x.Key.Currency, x.Key.Name, x.Sum(row => row.Amount)))
            .ToArray();

        // Do not include descriptions: analytical questions need amounts and classifications, not free text.
        var accounts = await db.Accounts.AsNoTracking().Where(x => x.IncludeInNetWorth)
            .OrderBy(x => x.Currency).ThenBy(x => x.Name)
            .Select(x => new FinanceAiAccountMetric(x.Currency, x.Name, x.Balance)).ToArrayAsync(ct);

        var forecasts = q.ForecastMonths == 0 ? Array.Empty<FinanceAiForecastMetric>() : await (
            from transaction in db.Transactions.AsNoTracking()
            join category in db.Categories.AsNoTracking() on transaction.CategoryId equals category.Id
            join account in db.Accounts.AsNoTracking() on transaction.AccountId equals account.Id
            where transaction.Status == TransactionStatus.Pending
                  && transaction.OccurredAt >= forecastFrom && transaction.OccurredAt < forecastTo
            orderby transaction.OccurredAt, transaction.Currency, category.Name
            select new FinanceAiForecastMetric(new DateOnly(transaction.OccurredAt.Year, transaction.OccurredAt.Month, 1),
                transaction.Currency, transaction.Flow.ToString(), category.Name, account.Name, transaction.Amount))
            .ToArrayAsync(ct);

        return new FinanceAiSnapshot(realizedMonths, realizedCategories, accounts, forecasts);
    }, ct);
}
