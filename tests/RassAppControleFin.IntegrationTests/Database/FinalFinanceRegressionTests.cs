using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using RassAppControleFin.Application.Abstractions.Persistence;
using RassAppControleFin.Application.Features.Finance;
using RassAppControleFin.Domain.Entities.Finance;
using RassAppControleFin.Infrastructure.Configuration;
using RassAppControleFin.Infrastructure.Persistence;
using RassAppControleFin.Infrastructure.Persistence.Seed;
using RassAppControleFin.MultiTenancy;
using RassAppControleFin.Security;
using RassAppControleFin.SharedKernel.Results;
using Xunit;

namespace RassAppControleFin.IntegrationTests.Database;

[Collection(PostgresCollection.Name)]
public sealed class FinalFinanceRegressionTests(PostgresFixture fixture)
{
    [Theory]
    [InlineData("Bank", 100)]
    [InlineData("Bank", 0)]
    [InlineData("Bank", -20)]
    [InlineData("Wallet", 100)]
    [InlineData("Wallet", 0)]
    [InlineData("Wallet", -20)]
    public async Task Paid_expense_can_create_deficit_without_changing_credit_limit(string type, decimal opening)
    {
        await using var c = new Case(fixture);
        var account = await c.Open(Math.Max(opening, 0), type);
        var category = await c.Category();
        if (opening < 0)
        {
            // Existing deficit comes from a valid paid expense, not an unsupported negative opening amount.
            var initialExpense = Ok(await c.Handler.Handle(new CreateTransactionCommand(Guid.NewGuid(), account.ResourceId,
                category.ResourceId, -opening, "BRL", "Expense", "Posted", DateTimeOffset.UtcNow,
                "Existing synthetic accounting deficit", account.Version), default));
            account = account with { Version = initialExpense.SourceVersion!.Value };
        }
        var command = new CreateTransactionCommand(Guid.NewGuid(), account.ResourceId, category.ResourceId,
            150m, "BRL", "Expense", "Posted", DateTimeOffset.UtcNow, "FIN03 isolated expense", account.Version);
        var paid = Ok(await c.Handler.Handle(command, default));
        var state = await c.State(account.ResourceId);
        Assert.Equal(opening - 150m, state.Balance); Assert.Equal(0m, state.Limit);
        Assert.Equal(state.Balance, state.LedgerSum);
        var replay = Ok(await c.Handler.Handle(command, default)); Assert.Equal(paid, replay);
        Assert.Equal(state, await c.State(account.ResourceId));
        var edited = Ok(await c.Handler.Handle(new UpdateAccountCommand(Guid.NewGuid(), account.ResourceId,
            state.Version, "Edited deficit fixture", 0, type, null, null, true), default));
        var renamed = await c.State(account.ResourceId);
        Assert.Equal(state.Balance, renamed.Balance); Assert.Equal(state.LedgerCount, renamed.LedgerCount);
        Assert.Equal(edited.Version, renamed.Version);
    }

    [Fact]
    public async Task Future_pending_entries_persist_without_debit_and_allow_negative_consolidated_projection()
    {
        await using var c = new Case(fixture);
        var account = await c.Open(50); var expense = await c.Category(); var income = await c.Category("Income");
        var future = DateTimeOffset.UtcNow.AddMonths(1);
        Ok(await c.Handler.Handle(new CreateTransactionCommand(Guid.NewGuid(), account.ResourceId, expense.ResourceId,
            80m, "BRL", "Expense", "Pending", future, "FIN03 future 1", account.Version), default));
        Ok(await c.Handler.Handle(new CreateTransactionCommand(Guid.NewGuid(), account.ResourceId, expense.ResourceId,
            20m, "BRL", "Expense", "Pending", future, "FIN03 future 2", account.Version), default));
        Ok(await c.Handler.Handle(new CreateTransactionCommand(Guid.NewGuid(), account.ResourceId, income.ResourceId,
            10m, "BRL", "Income", "Pending", future, "FIN03 expected income", account.Version), default));
        var state = await c.State(account.ResourceId); Assert.Equal(50m, state.Balance); Assert.Equal(1, state.LedgerCount);
        // New context verifies committed state rather than EF tracked values.
        await using var reloaded = new Case(fixture);
        await using var scope = await reloaded.Scope();
        var entries = await reloaded.Db.Transactions.AsNoTracking().Where(x => x.AccountId == account.ResourceId).ToListAsync();
        Assert.Equal(3, entries.Count); Assert.All(entries, x => Assert.Equal(TransactionStatus.Pending, x.Status));
        Assert.Equal(-40m, state.Balance + entries.Sum(x => x.Flow == FinancialFlow.Income ? x.Amount : -x.Amount));
    }

    [Fact]
    public async Task Pending_paid_pending_paid_and_cancel_transitions_have_exactly_one_effect_each()
    {
        await using var c = new Case(fixture);
        var account = await c.Open(100); var category = await c.Category(); var future = DateTimeOffset.UtcNow.AddDays(10);
        var transaction = Ok(await c.Handler.Handle(new CreateTransactionCommand(Guid.NewGuid(), account.ResourceId,
            category.ResourceId, 150, "BRL", "Expense", "Pending", future, "FIN03 transition", account.Version), default));
        foreach (var (status, expected) in new[] { ("Posted", -50m), ("Pending", 100m), ("Posted", -50m) })
        {
            var state = await c.State(account.ResourceId);
            var edit = new EditTransactionCommand(Guid.NewGuid(), transaction.ResourceId, transaction.Version,
                category.ResourceId, 150, "BRL", status, future, "FIN03 transition", state.Version);
            transaction = Ok(await c.Handler.Handle(edit, default));
            var after = await c.State(account.ResourceId); Assert.Equal(expected, after.Balance); Assert.Equal(expected, after.LedgerSum);
            Assert.Equal(transaction, Ok(await c.Handler.Handle(edit, default))); Assert.Equal(after, await c.State(account.ResourceId));
        }
        var beforeDescription = await c.State(account.ResourceId);
        var descriptionOnly = new EditTransactionCommand(Guid.NewGuid(), transaction.ResourceId, transaction.Version,
            category.ResourceId, 150, "BRL", "Posted", future, "Description only", beforeDescription.Version);
        transaction = Ok(await c.Handler.Handle(descriptionOnly, default));
        Assert.Equal(beforeDescription, await c.State(account.ResourceId));
        Assert.False((await c.Handler.Handle(descriptionOnly with { OperationId = Guid.NewGuid() }, default)).IsSuccess);
        var cancel = new CancelTransactionCommand(Guid.NewGuid(), transaction.ResourceId, transaction.Version, beforeDescription.Version);
        var cancelled = Ok(await c.Handler.Handle(cancel, default));
        var final = await c.State(account.ResourceId); Assert.Equal(100m, final.Balance); Assert.Equal(100m, final.LedgerSum);
        Assert.Equal(cancelled, Ok(await c.Handler.Handle(cancel, default))); Assert.Equal(final, await c.State(account.ResourceId));
        await using var scope = await c.Scope();
        Assert.Equal(TransactionStatus.Cancelled, (await c.Db.Transactions.SingleAsync(x => x.Id == transaction.ResourceId)).Status);
    }

    [Fact]
    public async Task Investment_and_transfer_restrictions_remain_and_failed_operations_leave_no_changes()
    {
        await using var c = new Case(fixture);
        var investment = await c.Open(0, "Investment"); var bank = await c.Open(0); var target = await c.Open(0);
        var category = await c.Category();
        Assert.False((await c.Handler.Handle(new CreateTransactionCommand(Guid.NewGuid(), investment.ResourceId,
            category.ResourceId, 1, "BRL", "Expense", "Posted", DateTimeOffset.UtcNow, "Invalid investment debit", investment.Version), default)).IsSuccess);
        var transfer = new TransferCommand(Guid.NewGuid(), bank.ResourceId, target.ResourceId, 1, "BRL", DateTimeOffset.UtcNow,
            "Restricted transfer", bank.Version, target.Version);
        Assert.False((await c.Handler.Handle(transfer, default)).IsSuccess);
        Assert.Equal(0m, (await c.State(investment.ResourceId)).Balance); Assert.Equal(0m, (await c.State(bank.ResourceId)).Balance);
        Assert.Equal(0m, (await c.State(target.ResourceId)).Balance);
    }

    [Fact]
    public async Task Another_user_in_same_tenant_cannot_pay_or_mutate_owned_accounts()
    {
        await using var alice = new Case(fixture); var account = await alice.Open(100); var category = await alice.Category();
        var before = await alice.State(account.ResourceId);
        await using var bob = new Case(fixture, DevelopmentSeed.Bob);
        Assert.False((await bob.Handler.Handle(new CreateTransactionCommand(Guid.NewGuid(), account.ResourceId,
            category.ResourceId, 20, "BRL", "Expense", "Posted", DateTimeOffset.UtcNow, "Forbidden", account.Version), default)).IsSuccess);
        Assert.Equal(before, await alice.State(account.ResourceId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invoice_partial_payment_or_inconsistent_debt_has_atomic_persisted_result(bool inconsistent)
    {
        await using var c = new Case(fixture);
        var account = await c.Open(5611.89m); var category = await c.Category();
        var card = Ok(await c.Handler.Handle(new CreateCardCommand(Guid.NewGuid(), "FIN04 synthetic card", "BRL", 10000,
            28, 28, "Synthetic", null, account.ResourceId, null), default));
        Ok(await c.Handler.Handle(new CreateCreditCardPurchaseCommand(Guid.NewGuid(), card.ResourceId, card.Version,
            category.ResourceId, 5614.57m, "BRL", DateTimeOffset.UtcNow, "FIN04 isolated purchase", 1), default));
        var invoice = await c.Invoice(card.ResourceId);
        Ok(await c.Handler.Handle(new PayCreditCardInvoiceCommand(Guid.NewGuid(), invoice.Id, invoice.Version,
            account.ResourceId, account.Version, 2600m, "BRL", DateTimeOffset.UtcNow, "Prior synthetic payment"), default));
        if (inconsistent)
        {
            // Reproduce observed drift ONLY in the disposable fixture, never in Production.
            await using var admin = fixture.CreateAdminContext();
            await admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE app.\"CreditCards\" SET \"Outstanding\"=2600, \"Version\"=\"Version\"+1 WHERE \"Id\"={card.ResourceId}");
        }
        var before = await c.State(account.ResourceId); invoice = await c.Invoice(card.ResourceId);
        var payment = new PayCreditCardInvoiceCommand(Guid.NewGuid(), invoice.Id, invoice.Version,
            account.ResourceId, before.Version, 3011.89m, "BRL", DateTimeOffset.UtcNow, "Requested partial payment");
        var result = await c.Handler.Handle(payment, default);
        if (inconsistent)
        {
            Assert.False(result.IsSuccess); Assert.Equal("CARD_PAYMENT_INVALID", result.Error!.Code);
            Assert.Equal(before, await c.State(account.ResourceId));
            var afterInvoice = await c.Invoice(card.ResourceId);
            Assert.Equal(invoice.PaidAmount, afterInvoice.PaidAmount); Assert.Equal(invoice.Version, afterInvoice.Version);
        }
        else
        {
            var receipt = Ok(result); Assert.Equal(0m, (await c.State(account.ResourceId)).Balance);
            var afterInvoice = await c.Invoice(card.ResourceId);
            Assert.Equal(5611.89m, afterInvoice.PaidAmount); Assert.Equal(2.68m, afterInvoice.TotalAmount - afterInvoice.PaidAmount);
            var after = await c.State(account.ResourceId);
            Assert.Equal(receipt, Ok(await c.Handler.Handle(payment, default))); Assert.Equal(after, await c.State(account.ResourceId));
        }
    }

    private static MutationReceipt Ok(Result<MutationReceipt> result)
    { Assert.True(result.IsSuccess, result.Error?.Code); return result.Value; }
    private sealed record AccountState(decimal Balance, decimal Limit, long Version, int LedgerCount, decimal LedgerSum);
    private sealed class Case : IAsyncDisposable
    {
        public AppDbContext Db { get; }
        public FinanceMutationHandlers Handler { get; }
        private readonly TenantTransactionFactory _transactions;
        public Case(PostgresFixture fixture, string subject = DevelopmentSeed.Alice)
        {
            Db = fixture.CreateContext(); var user = new FinanceUser(subject); var tenant = new TestTenant(DevelopmentSeed.TenantA);
            _transactions = new(Db, tenant, user, Options.Create(new DatabaseOptions()));
            Handler = new(new FinanceUnitFactory(Db, _transactions, tenant, user), user, tenant);
        }
        public async Task<MutationReceipt> Open(decimal balance, string type = "Bank") =>
            Ok(await Handler.Handle(new OpenAccountCommand(Guid.NewGuid(), "FIN03 " + Guid.NewGuid().ToString("N"), "BRL", balance, AccountType: type), default));
        public async Task<MutationReceipt> Category(string flow = "Expense") =>
            Ok(await Handler.Handle(new CreateCategoryCommand(Guid.NewGuid(), "FIN03 " + Guid.NewGuid().ToString("N"), flow), default));
        public async Task<ITenantTransaction> Scope()
        {
            var scope = await _transactions.BeginAsync(default); Assert.True(scope.IsSuccess, scope.Error?.Code); return scope.Value;
        }
        public async Task<AccountState> State(Guid id)
        {
            await using var scope = await Scope();
            var account = await Db.Accounts.AsNoTracking().SingleAsync(x => x.Id == id);
            var count = await Db.Database.SqlQuery<int>($"SELECT count(*)::integer AS \"Value\" FROM app.\"LedgerEntries\" WHERE \"AccountId\"={id}").SingleAsync();
            var sum = await Db.Database.SqlQuery<decimal>($"SELECT coalesce(sum(\"Delta\"),0) AS \"Value\" FROM app.\"LedgerEntries\" WHERE \"AccountId\"={id}").SingleAsync();
            return new(account.Balance, account.OverdraftLimit, account.Version, count, sum);
        }
        public async Task<CreditCardInvoice> Invoice(Guid cardId)
        {
            await using var scope = await Scope();
            return await Db.CreditCardInvoices.AsNoTracking().SingleAsync(x => x.CardId == cardId);
        }
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }
    private sealed record TestTenant(Guid? TenantId) : ITenantContext { public bool IsResolved => TenantId is not null; }
    private sealed class FinanceUser(string subject) : IUserContext
    {
        public bool IsAuthenticated => true;
        public string Subject => subject;
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>
        {
            RassAppControleFin.Security.Permissions.AccountsRead, RassAppControleFin.Security.Permissions.AccountsWrite,
            RassAppControleFin.Security.Permissions.TransfersWrite, RassAppControleFin.Security.Permissions.TransactionsRead,
            RassAppControleFin.Security.Permissions.TransactionsWrite, RassAppControleFin.Security.Permissions.CategoriesRead,
            RassAppControleFin.Security.Permissions.CategoriesWrite, RassAppControleFin.Security.Permissions.CreditCardsRead,
            RassAppControleFin.Security.Permissions.CreditCardsWrite
        };
    }
}