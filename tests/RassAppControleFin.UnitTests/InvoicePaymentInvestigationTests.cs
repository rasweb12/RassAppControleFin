using System.Reflection;
using RassAppControleFin.Application.Abstractions.Persistence;
using RassAppControleFin.Application.Features.Finance;
using RassAppControleFin.Domain.Entities.Finance;
using RassAppControleFin.Domain.ValueObjects;
using RassAppControleFin.MultiTenancy;
using RassAppControleFin.Security;
using RassAppControleFin.SharedKernel.Results;
using Xunit;

namespace RassAppControleFin.UnitTests;

public sealed class InvoicePaymentInvestigationTests
{
    [Theory]
    [InlineData(0, 1000)]
    [InlineData(1, 1000)]
    [InlineData(1, 3011.89)]
    public async Task Partial_payment_uses_requested_amount_not_invoice_total(decimal alreadyPaid, decimal amount)
    {
        var (handler, unit, command) = Setup(3011.89m, 3014.57m, alreadyPaid, amount);
        var result = await handler.Handle(command, default);
        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal(3011.89m - amount, unit.Account.Balance);
        Assert.Equal(alreadyPaid + amount, unit.Invoice.PaidAmount);
        Assert.Equal(3014.57m - alreadyPaid - amount, unit.Card.Outstanding);
        Assert.Equal("PartiallyPaid", unit.Invoice.Status);
        Assert.Equal(new[] { -amount }, unit.Entries);
        Assert.Equal(new[] { amount }, unit.Movements);
        Assert.Equal(1, unit.Commits);
        Assert.Equal(result.Value, (await handler.Handle(command, default)).Value);
        Assert.Equal(1, unit.Commits);
        Assert.Single(unit.Entries);
        Assert.Single(unit.Movements);
        Assert.Equal("OPERATION_REUSED", (await handler.Handle(command with { Amount = amount - 0.01m }, default)).Error?.Code);
        Assert.Equal("VERSION_CONFLICT", (await handler.Handle(command with { OperationId = Guid.NewGuid() }, default)).Error?.Code);
    }

    [Fact]
    public async Task Full_payment_is_allowed_when_remaining_amount_fits_balance()
    {
        var (handler, unit, command) = Setup(75m, 100m, 40m, 60m);
        Assert.True((await handler.Handle(command, default)).IsSuccess);
        Assert.Equal("Paid", unit.Invoice.Status);
        Assert.Equal(15m, unit.Account.Balance);
        Assert.Equal(0m, unit.Card.Outstanding);
        Assert.Equal(100m, unit.Invoice.PaidAmount);
        Assert.Equal("INVOICE_PAYMENT_INVALID", (await handler.Handle(command with
            { OperationId = Guid.NewGuid(), InvoiceVersion = unit.Invoice.Version, AccountVersion = unit.Account.Version }, default)).Error?.Code);
        Assert.Single(unit.Entries);
        Assert.Equal(1, unit.Commits);
    }

    [Theory]
    [InlineData(3011.89, 3014.57, 0, 3014.57)]
    [InlineData(3011.89, 3014.57, 1, 3013.57)]
    [InlineData(0, 100, 0, 1)]
    [InlineData(-25, 100, 0, 1)]
    public async Task Insufficient_account_balance_does_not_gain_credit_from_card_limit_or_FIN03(
        decimal balance, decimal total, decimal paid, decimal amount)
    {
        var (handler, unit, command) = Setup(balance, total, paid, amount);
        var result = await handler.Handle(command, default);
        Assert.Equal("CARD_PAYMENT_INVALID", result.Error?.Code);
        Assert.Equal(balance, unit.Account.Balance);
        Assert.Equal(0m, unit.Account.OverdraftLimit);
        Assert.Equal(total - paid, unit.Card.Outstanding);
        Assert.Empty(unit.Entries);
        Assert.Empty(unit.Movements);
        Assert.Equal(0, unit.Commits);
        // This in-memory unit does not emulate EF transaction rollback. Persisted
        // invoice rollback requires the separately authorized PostgreSQL test.
    }

    [Fact]
    public async Task Inconsistent_card_outstanding_is_also_reported_as_generic_payment_invalid()
    {
        var (handler, unit, command) = Setup(3011.89m, 3014.57m, 1m, 1000m);
        Assert.True(unit.Card.TryPay(Money.Create(2513.57m, "BRL")));
        var result = await handler.Handle(command, default);
        Assert.Equal("CARD_PAYMENT_INVALID", result.Error?.Code);
        Assert.Equal(0, unit.Commits);
        Assert.Empty(unit.Entries);
        Assert.Empty(unit.Movements);
        // Demonstrates the ambiguity of the message, not the cause in the PO data.
    }

    private static (FinanceMutationHandlers, PaymentUnit, PayCreditCardInvoiceCommand) Setup(
        decimal balance, decimal total, decimal paid, decimal amount)
    {
        var service = DispatchProxy.Create<IFinanceUnit, PaymentUnit>();
        var unit = (PaymentUnit)service;
        unit.Interface = service;
        var tenantId = Guid.NewGuid();
        unit.Account = Account.Open(Guid.NewGuid(), tenantId, "synthetic", "Nubank sintética",
            Money.Create(Math.Max(balance, 0), "BRL", true), DateTimeOffset.UtcNow);
        if (balance < 0) Assert.True(unit.Account.TryApplyTransaction(balance, FinancialFlow.Expense));
        unit.Card = CreditCard.Create(Guid.NewGuid(), tenantId, "synthetic", "Cartão sintético",
            Money.Create(10000m, "BRL"), 5, 10, DateTimeOffset.UtcNow);
        Assert.True(unit.Card.TryCharge(Money.Create(total, "BRL")));
        unit.Invoice = CreditCardInvoice.Open(Guid.NewGuid(), tenantId, "synthetic", unit.Card.Id,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 10), "BRL", DateTimeOffset.UtcNow);
        unit.Invoice.AddCharge(Money.Create(total, "BRL"));
        if (paid > 0)
        {
            unit.Invoice.RegisterPayment(Money.Create(paid, "BRL"));
            Assert.True(unit.Card.TryPay(Money.Create(paid, "BRL")));
        }
        var handler = new FinanceMutationHandlers(new Factory(service), new User(), new Tenant(tenantId));
        return (handler, unit, new PayCreditCardInvoiceCommand(Guid.NewGuid(), unit.Invoice.Id,
            unit.Invoice.Version, unit.Account.Id, unit.Account.Version, amount, "BRL", DateTimeOffset.UtcNow, "Sintético"));
    }
    private sealed record Factory(IFinanceUnit Unit) : IFinanceUnitFactory
    {
        public Task<Result<IFinanceUnit>> BeginAsync(CancellationToken ct) => Task.FromResult(Result<IFinanceUnit>.Success(Unit));
    }
    private sealed record Tenant(Guid? TenantId) : ITenantContext { public bool IsResolved => true; }
    private sealed class User : IUserContext
    {
        public bool IsAuthenticated => true;
        public string Subject => "synthetic";
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>
            { RassAppControleFin.Security.Permissions.AccountsWrite, RassAppControleFin.Security.Permissions.CreditCardsWrite };
    }
    public class PaymentUnit : ExpenseMutationTests.Unit
    {
        public CreditCard Card = null!;
        public CreditCardInvoice Invoice = null!;
        public int Commits;
        public List<decimal> Movements { get; } = [];
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case "CardAsync": return Task.FromResult<CreditCard?>((Guid)args![0]! == Card.Id ? Card : null);
                case "CreditCardInvoiceAsync": return Task.FromResult<CreditCardInvoice?>((Guid)args![0]! == Invoice.Id ? Invoice : null);
                case "CardMovement": Movements.Add((decimal)args![3]!); return null;
                case "CommitAsync": Commits++; break;
            }
            return base.Invoke(method, args);
        }
    }
}
