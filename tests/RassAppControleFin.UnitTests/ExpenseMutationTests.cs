using System.Reflection;
using System.Text.Json;
using RassAppControleFin.Application.Abstractions.Persistence;
using RassAppControleFin.Application.Features.Finance;
using RassAppControleFin.Domain.Entities.Finance;
using RassAppControleFin.Domain.ValueObjects;
using RassAppControleFin.MultiTenancy;
using RassAppControleFin.Security;
using RassAppControleFin.SharedKernel.Results;
using Xunit;

namespace RassAppControleFin.UnitTests;

public sealed class ExpenseMutationTests
{
    [Theory]
    [InlineData(AccountType.Bank)]
    [InlineData(AccountType.Wallet)]
    public async Task Handler_posts_deficit_replays_receipts_preserves_metadata_and_reverses_once(AccountType type)
    {
        var (handler, unit) = Setup(type);
        var day = DateTimeOffset.UtcNow.AddDays(3);
        var create = new CreateTransactionCommand(Guid.NewGuid(), unit.Account.Id, unit.Category.Id,
            50m, "BRL", "Expense", "Posted", day, "Original", unit.Account.Version);
        var result = await handler.Handle(create, default);
        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal(-50m, unit.Account.Balance);
        Assert.Single(unit.Entries);
        Assert.Equal(result.Value, (await handler.Handle(create, default)).Value);
        Assert.Equal("OPERATION_REUSED", (await handler.Handle(create with { Amount = 51m }, default)).Error?.Code);
        Assert.Single(unit.Entries);

        var expense = unit.Transaction!;
        var accountVersion = unit.Account.Version;
        var edit = new EditTransactionCommand(Guid.NewGuid(), expense.Id, expense.Version,
            unit.Category.Id, expense.Amount, "BRL", "Posted", day, "Descrição alterada", accountVersion);
        Assert.True((await handler.Handle(edit, default)).IsSuccess);
        Assert.Equal(TransactionStatus.Posted, expense.Status);
        Assert.Equal(-50m, unit.Account.Balance);
        Assert.Equal(accountVersion, unit.Account.Version);
        Assert.Single(unit.Entries);
        Assert.True((await handler.Handle(edit, default)).IsSuccess);
        Assert.Single(unit.Entries);

        var cancel = new CancelTransactionCommand(Guid.NewGuid(), expense.Id, expense.Version, unit.Account.Version);
        Assert.True((await handler.Handle(cancel, default)).IsSuccess);
        Assert.Equal(0m, unit.Account.Balance);
        Assert.Equal(TransactionStatus.Cancelled, expense.Status);
        Assert.Equal(2, unit.Entries.Count);
        Assert.True((await handler.Handle(cancel, default)).IsSuccess);
        Assert.Equal(2, unit.Entries.Count);
        Assert.False((await handler.Handle(cancel with { OperationId = Guid.NewGuid(), Version = expense.Version }, default)).IsSuccess);
        Assert.Equal(0m, unit.Account.Balance);
    }

    [Fact]
    public async Task Handler_pending_posted_pending_and_cancel_apply_only_realized_delta()
    {
        var (handler, unit) = Setup(AccountType.Wallet);
        var day = DateTimeOffset.UtcNow.AddDays(1);
        var create = new CreateTransactionCommand(Guid.NewGuid(), unit.Account.Id, unit.Category.Id,
            60m, "BRL", "Expense", "Pending", day, "Prevista", unit.Account.Version);
        Assert.True((await handler.Handle(create, default)).IsSuccess);
        Assert.Equal(0m, unit.Account.Balance);
        Assert.Empty(unit.Entries);
        var expense = unit.Transaction!;
        var pay = new EditTransactionCommand(Guid.NewGuid(), expense.Id, expense.Version,
            unit.Category.Id, 60m, "BRL", "Posted", DateTimeOffset.UtcNow, "Paga", unit.Account.Version);
        Assert.True((await handler.Handle(pay, default)).IsSuccess);
        Assert.Equal(-60m, unit.Account.Balance);
        Assert.True((await handler.Handle(pay, default)).IsSuccess);
        Assert.Single(unit.Entries);
        var pending = pay with { OperationId = Guid.NewGuid(), Version = expense.Version,
            AccountVersion = unit.Account.Version, Status = "Pending" };
        Assert.True((await handler.Handle(pending, default)).IsSuccess);
        Assert.Equal(0m, unit.Account.Balance);
        Assert.True((await handler.Handle(pending, default)).IsSuccess);
        Assert.Equal(2, unit.Entries.Count);
        Assert.True((await handler.Handle(new CancelTransactionCommand(Guid.NewGuid(), expense.Id,
            expense.Version, unit.Account.Version), default)).IsSuccess);
        Assert.Equal(0m, unit.Account.Balance);
        Assert.Equal(2, unit.Entries.Count);
    }

    [Fact]
    public async Task Handler_still_requires_authorization_and_account_version()
    {
        var (handler, unit) = Setup(AccountType.Bank);
        var command = new CreateTransactionCommand(Guid.NewGuid(), unit.Account.Id, unit.Category.Id,
            20m, "BRL", "Expense", "Posted", DateTimeOffset.UtcNow, "Teste", 99);
        Assert.Equal("VERSION_CONFLICT", (await handler.Handle(command, default)).Error?.Code);
        Assert.Empty(unit.Entries);
        var user = new TestUser(false);
        var denied = new FinanceMutationHandlers(new Factory(unit.Interface), user, new Tenant(unit.Account.TenantId));
        Assert.Equal("IDENTITY_REQUIRED", (await denied.Handle(command, default)).Error?.Code);
        Assert.Equal(0m, unit.Account.Balance);
    }

    [Theory]
    [InlineData(AccountType.Bank)]
    [InlineData(AccountType.Wallet)]
    public async Task Metadata_update_of_deficit_account_preserves_balance_ledger_and_receipt_idempotency(AccountType type)
    {
        var (handler, unit) = Setup(type);
        Assert.True(unit.Account.TryApplyTransaction(-75m, FinancialFlow.Expense));
        var previousVersion = unit.Account.Version;
        var command = new UpdateAccountCommand(Guid.NewGuid(), unit.Account.Id, previousVersion,
            "Conta revisada", unit.Account.OverdraftLimit, type.ToString(), "Sintético", "Instituição", false);

        var result = await handler.Handle(command, default);
        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal(previousVersion + 1, result.Value.Version);
        Assert.Equal(-75m, unit.Account.Balance);
        Assert.Equal(0m, unit.Account.OverdraftLimit);
        Assert.Empty(unit.Entries);
        Assert.Equal(result.Value, (await handler.Handle(command, default)).Value);
        Assert.Equal(result.Value.Version, unit.Account.Version);
        Assert.Equal(-75m, unit.Account.Balance);
        Assert.Empty(unit.Entries);
        Assert.Equal("OPERATION_REUSED", (await handler.Handle(command with { Name = "Divergente" }, default)).Error?.Code);
        Assert.Equal("VERSION_CONFLICT", (await handler.Handle(command with { OperationId = Guid.NewGuid() }, default)).Error?.Code);
        Assert.Equal("Conta revisada", unit.Account.Name);
        Assert.Equal(-75m, unit.Account.Balance);
        Assert.Empty(unit.Entries);
    }
    private static (FinanceMutationHandlers, Unit) Setup(AccountType type)
    {
        var service = DispatchProxy.Create<IFinanceUnit, Unit>();
        var unit = (Unit)service;
        unit.Interface = service;
        var tenant = Guid.NewGuid();
        unit.Account = Account.Open(Guid.NewGuid(), tenant, "synthetic", "Conta",
            Money.Create(0m, "BRL", true), DateTimeOffset.UtcNow, type: type);
        unit.Category = Category.Create(Guid.NewGuid(), tenant, "synthetic", "Categoria", FinancialFlow.Expense, DateTimeOffset.UtcNow);
        return (new FinanceMutationHandlers(new Factory(service), new TestUser(true), new Tenant(tenant)), unit);
    }
    private sealed record Factory(IFinanceUnit Unit) : IFinanceUnitFactory
    {
        public Task<Result<IFinanceUnit>> BeginAsync(CancellationToken ct) => Task.FromResult(Result<IFinanceUnit>.Success(Unit));
    }
    private sealed record Tenant(Guid? TenantId) : ITenantContext { public bool IsResolved => TenantId.HasValue; }
    private sealed record TestUser(bool IsAuthenticated) : IUserContext
    {
        public string Subject => "synthetic";
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>
            { RassAppControleFin.Security.Permissions.TransactionsWrite, RassAppControleFin.Security.Permissions.AccountsWrite };
    }
    // Controlled in-memory unit: exercise real handlers and receipt replay, not database/RLS.
    public class Unit : DispatchProxy
    {
        public IFinanceUnit Interface = null!;
        public Account Account = null!;
        public Category Category = null!;
        public FinancialTransaction? Transaction;
        public List<decimal> Entries { get; } = [];
        private readonly Dictionary<Guid, (string Hash, string Receipt)> _receipts = [];
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            var values = args!;
            switch (method!.Name)
            {
                case "ClaimAsync":
                    var id = (Guid)values[0]!;
                    if (!_receipts.TryGetValue(id, out var previous))
                        return Task.FromResult(Result<ReceiptLookup>.Success(new(false, null)));
                    return Task.FromResult(previous.Hash == (string)values[1]!
                        ? Result<ReceiptLookup>.Success(new(true, previous.Receipt))
                        : Result<ReceiptLookup>.Failure(new("OPERATION_REUSED", "Operação reutilizada", ErrorType.Conflict)));
                case "AccountAsync": return Task.FromResult<Account?>((Guid)values[0]! == Account.Id ? Account : null);
                case "CategoryAsync": return Task.FromResult<Category?>((Guid)values[0]! == Category.Id ? Category : null);
                case "TransactionAsync": return Task.FromResult(Transaction?.Id == (Guid)values[0]! ? Transaction : null);
                case "InvoiceAccountingMatchesAsync": return Task.FromResult(true);
                case "BudgetAlertsAsync": return Task.FromResult<IReadOnlyList<BudgetAlert>>([]);
                case "Ledger": Entries.Add((decimal)values[1]!); return null;
                case "Add": if (values[0] is FinancialTransaction added) Transaction = added; return null;
                case "CommitAsync":
                    _receipts.Add((Guid)values[0]!, ((string)values[1]!, JsonSerializer.Serialize((MutationReceipt)values[2]!)));
                    return Task.FromResult(Result.Success());
                case "DisposeAsync": return ValueTask.CompletedTask;
                default: throw new NotSupportedException(method.Name);
            }
        }
    }
}
