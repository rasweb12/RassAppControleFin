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
            Money.Create(Math.Max(balance, 0), "BRL", true), now, overdraftLimit: 200);
        if (balance < 0) Assert.True(account.TryApply(balance));
        var originalVersion = account.Version;
        var expense = FinancialTransaction.Create(Guid.NewGuid(), account.TenantId, "synthetic",
            account.Id, Guid.NewGuid(), Money.Create(50m, "BRL"), FinancialFlow.Expense,
            status, status == TransactionStatus.Pending ? now.AddDays(5) : now, "Sintetica", now);

        Assert.Equal(status == TransactionStatus.Pending ? 0m : -50m, expense.PostedDelta);
        if (expense.PostedDelta != 0) Assert.True(account.TryApply(expense.PostedDelta));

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
        Assert.True(account.TryApply(expense.PostedDelta - previous));
        Assert.Equal(-50.25m, account.Balance);

        Assert.True(account.TryApply(-expense.PostedDelta));
        expense.Cancel();
        Assert.Equal(0m, account.Balance);
        Assert.Equal(0m, expense.PostedDelta);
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