using RassAppControleFin.Domain.Entities.Finance;
using RassAppControleFin.Domain.ValueObjects;
using Xunit;

namespace RassAppControleFin.UnitTests;

public sealed class ExpenseStatusTests
{
    [Theory]
    [InlineData(100, TransactionStatus.Pending)]
    [InlineData(0, TransactionStatus.Pending)]
    [InlineData(25, TransactionStatus.Pending)]
    [InlineData(-25, TransactionStatus.Pending)]
    [InlineData(100, TransactionStatus.Posted)]
    [InlineData(0, TransactionStatus.Posted)]
    [InlineData(25, TransactionStatus.Posted)]
    [InlineData(-25, TransactionStatus.Posted)]
    public void Expense_posting_affects_realized_balance_only_when_paid(
        int balance, TransactionStatus status)
    {
        var now = DateTimeOffset.UtcNow;
        var account = Account.Open(Guid.NewGuid(), Guid.NewGuid(), "synthetic", "Conta",
            Money.Create(Math.Max(balance, 0), "BRL", true), now, overdraftLimit: 0);
        if (balance < 0) Assert.True(account.TryApplyTransaction(balance, FinancialFlow.Expense));
        var originalVersion = account.Version;
        var expense = FinancialTransaction.Create(Guid.NewGuid(), account.TenantId, "synthetic",
            account.Id, Guid.NewGuid(), Money.Create(50m, "BRL"), FinancialFlow.Expense,
            status, status == TransactionStatus.Pending ? now.AddDays(5) : now, "Sintetica", now);

        Assert.Equal(status == TransactionStatus.Pending ? 0m : -50m, expense.PostedDelta);
        if (expense.PostedDelta != 0) Assert.True(account.TryApplyTransaction(expense.PostedDelta, FinancialFlow.Expense));

        Assert.Equal(status == TransactionStatus.Pending ? balance : balance - 50m, account.Balance);
        Assert.Equal(status == TransactionStatus.Pending ? originalVersion : originalVersion + 1, account.Version);
    }

    [Fact]
    public void Marking_pending_expense_paid_then_cancelling_has_exactly_one_debit_and_reversal()
    {
        var now = DateTimeOffset.UtcNow;
        var account = Account.Open(Guid.NewGuid(), Guid.NewGuid(), "synthetic", "Conta",
            Money.Create(0m, "BRL", true), now, overdraftLimit: 100);
        var category = Guid.NewGuid();
        var expense = FinancialTransaction.Create(Guid.NewGuid(), account.TenantId, "synthetic",
            account.Id, category, Money.Create(50.25m, "BRL"), FinancialFlow.Expense,
            TransactionStatus.Pending, now.AddDays(1), "Prevista", now);
        Assert.Equal(0m, expense.PostedDelta);

        var previous = expense.PostedDelta;
        expense.Edit(category, Money.Create(50.25m, "BRL"), TransactionStatus.Posted, now, "Paga");
        Assert.True(account.TryApplyTransaction(expense.PostedDelta - previous, FinancialFlow.Expense));
        Assert.Equal(-50.25m, account.Balance);

        Assert.True(account.TryApplyTransaction(-expense.PostedDelta, FinancialFlow.Expense));
        expense.Cancel();
        Assert.Equal(0m, account.Balance);
        Assert.Equal(0m, expense.PostedDelta);
    }

    [Theory]
    [InlineData(AccountType.Bank)]
    [InlineData(AccountType.Wallet)]
    public void Accounting_deficit_is_not_credit_available_for_transfers_or_cards(AccountType type)
    {
        var account = Account.Open(Guid.NewGuid(), Guid.NewGuid(), "synthetic", "Conta",
            Money.Create(0m, "BRL", true), DateTimeOffset.UtcNow, type: type);
        Assert.True(account.TryApplyTransaction(-100m, FinancialFlow.Expense));
        Assert.True(account.TryApplyTransaction(-25m, FinancialFlow.Expense));
        Assert.Equal(-125m, account.Balance);
        Assert.Equal(0m, account.OverdraftLimit);
        Assert.False(account.TryApply(-1m));
        Assert.True(account.TryApplyTransaction(25m, FinancialFlow.Income));
        Assert.Equal(-100m, account.Balance);
        Assert.True(account.TryApplyTransaction(100m, FinancialFlow.Expense));
        Assert.Equal(0m, account.Balance);
    }

    [Fact]
    public void Accounting_path_preserves_precision_bounds_archive_and_investment_rules()
    {
        var account = Account.Open(Guid.NewGuid(), Guid.NewGuid(), "synthetic", "Conta",
            Money.Create(0m, "BRL", true), DateTimeOffset.UtcNow);
        Assert.False(account.TryApplyTransaction(-0.001m, FinancialFlow.Expense));
        Assert.False(account.TryApplyTransaction(-Money.Maximum - 0.01m, FinancialFlow.Expense));
        Assert.True(account.TryApplyTransaction(-Money.Maximum, FinancialFlow.Expense));
        Assert.False(account.TryApplyTransaction(-0.01m, FinancialFlow.Expense));
        account.Archive();
        Assert.False(account.TryApplyTransaction(1m, FinancialFlow.Expense));
        var investment = Account.Open(Guid.NewGuid(), Guid.NewGuid(), "synthetic", "Investimento",
            Money.Create(0m, "BRL", true), DateTimeOffset.UtcNow, type: AccountType.Investment);
        Assert.False(investment.TryApplyTransaction(-1m, FinancialFlow.Expense));
    }
    [Fact]
    public void Configured_account_limit_is_preserved_for_paid_expenses_and_transfers()
    {
        var account = Account.Open(Guid.NewGuid(), Guid.NewGuid(), "synthetic", "Conta",
            Money.Create(0m, "BRL", true), DateTimeOffset.UtcNow, overdraftLimit: 50);
        Assert.True(account.TryApply(-50m));
        Assert.False(account.TryApply(-0.01m));
        Assert.Equal(-50m, account.Balance);
    }
}