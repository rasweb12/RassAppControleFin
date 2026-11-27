using RassAppControleFin.Domain.Entities.Finance;
using RassAppControleFin.Domain.ValueObjects;
using Xunit;

namespace RassAppControleFin.UnitTests;

public sealed class AccountDetailsDeficitTests
{
    [Theory]
    [InlineData(AccountType.Bank, 0)]
    [InlineData(AccountType.Wallet, 0)]
    [InlineData(AccountType.Bank, 25)]
    [InlineData(AccountType.Wallet, 25)]
    public void Metadata_edit_accepts_accounting_deficit_without_changing_balance_credit_or_scope(AccountType type, int limit)
    {
        var account = Create(type, limit);
        Assert.True(account.TryApplyTransaction(-150m, FinancialFlow.Expense));
        var identity = (account.Id, account.TenantId, account.UserId, account.Currency, account.CreatedAt);
        var version = account.Version;

        account.UpdateDetails("  Conta revisada  ", type, "  Subtipo  ", "  Instituição  ", false, limit);

        Assert.Equal("Conta revisada", account.Name);
        Assert.Equal("Subtipo", account.Subtype);
        Assert.Equal("Instituição", account.Institution);
        Assert.False(account.IncludeInNetWorth);
        Assert.Equal(type, account.Type);
        Assert.Equal(-150m, account.Balance);
        Assert.Equal(limit, account.OverdraftLimit);
        Assert.Equal(version + 1, account.Version);
        Assert.Equal(identity, (account.Id, account.TenantId, account.UserId, account.Currency, account.CreatedAt));
        var saved = Snapshot(account);
        Assert.False(account.TryApply(-0.01m));
        Assert.Equal(saved, Snapshot(account));
    }

    [Theory]
    [InlineData(AccountType.Bank)]
    [InlineData(AccountType.Wallet)]
    public void Switching_between_eligible_types_preserves_the_deficit_and_existing_limit(AccountType original)
    {
        var account = Create(original);
        Assert.True(account.TryApplyTransaction(-50m, FinancialFlow.Expense));
        var target = original == AccountType.Bank ? AccountType.Wallet : AccountType.Bank;
        account.UpdateDetails("Classificação", target, null, null, true, 0m);
        Assert.Equal(target, account.Type);
        Assert.Equal(-50m, account.Balance);
        Assert.Equal(0m, account.OverdraftLimit);
    }

    [Theory]
    [InlineData(AccountType.Bank)]
    [InlineData(AccountType.Wallet)]
    public void Moving_an_incompatible_deficit_to_investment_is_rejected_atomically(AccountType original)
    {
        var account = Create(original);
        Assert.True(account.TryApplyTransaction(-50m, FinancialFlow.Expense));
        var before = Snapshot(account);
        Assert.Throws<ArgumentException>(() => account.UpdateDetails("Não salvar", AccountType.Investment,
            "Outro", "Outra", false, 0m));
        Assert.Equal(before, Snapshot(account));
    }

    [Fact]
    public void Investment_metadata_edit_preserves_its_financial_limit()
    {
        var account = Create(AccountType.Investment, 200m);
        Assert.True(account.TryApply(-150m));
        account.UpdateDetails("Investimento revisado", AccountType.Investment, "Fundo", null, false, 200m);
        Assert.Equal(-150m, account.Balance);
        Assert.Equal(200m, account.OverdraftLimit);
        var before = Snapshot(account);
        Assert.Throws<ArgumentException>(() => account.UpdateDetails("Rejeitado", AccountType.Investment,
            null, null, true, 100m));
        Assert.Equal(before, Snapshot(account));
        Assert.False(account.TryApplyTransaction(-50.01m, FinancialFlow.Expense));
        Assert.Equal(before, Snapshot(account));
    }

    [Theory]
    [InlineData(AccountType.Bank)]
    [InlineData(AccountType.Wallet)]
    public void Credit_limit_changes_keep_the_existing_financial_restriction(AccountType type)
    {
        var account = Create(type, 200m);
        Assert.True(account.TryApply(-150m));
        var before = Snapshot(account);
        Assert.Throws<ArgumentException>(() => account.UpdateDetails("Não salvar", type, "Novo", "Nova", false, 100m));
        Assert.Equal(before, Snapshot(account));
        account.UpdateDetails("Limite explícito", type, "Subtipo", "Instituição", true, 250m);
        Assert.Equal(-150m, account.Balance);
        Assert.Equal(250m, account.OverdraftLimit);
    }

    [Theory]
    [InlineData("name")]
    [InlineData("subtype")]
    [InlineData("institution")]
    [InlineData("type")]
    [InlineData("limit")]
    [InlineData("precision")]
    public void Invalid_details_do_not_partially_mutate_the_account(string invalid)
    {
        var account = Create(AccountType.Bank);
        Assert.True(account.TryApplyTransaction(-50m, FinancialFlow.Expense));
        var before = Snapshot(account);
        Assert.Throws<ArgumentException>(() => account.UpdateDetails(
            invalid == "name" ? " " : "Novo nome",
            invalid == "type" ? (AccountType)999 : AccountType.Wallet,
            invalid == "subtype" ? new string('s', 51) : "Novo subtipo",
            invalid == "institution" ? new string('i', 121) : "Nova instituição",
            false, invalid == "limit" ? -1m : invalid == "precision" ? .001m : 0m));
        Assert.Equal(before, Snapshot(account));
    }

    private static Account Create(AccountType type, decimal limit = 0m) =>
        Account.Open(Guid.NewGuid(), Guid.NewGuid(), "synthetic", "Original",
            Money.Create(0m, "BRL", true), DateTimeOffset.UtcNow, limit, type, "Original", "Original");

    private static object Snapshot(Account account) =>
        (account.Name, account.Type, account.Subtype, account.Institution,
            account.IncludeInNetWorth, account.OverdraftLimit, account.Balance, account.Version);
}
