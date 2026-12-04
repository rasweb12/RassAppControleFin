using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RassAppControleFin.Application.Features.Finance;
using RassAppControleFin.Infrastructure.Configuration;
using RassAppControleFin.Infrastructure.Persistence;
using RassAppControleFin.Infrastructure.Persistence.Seed;
using RassAppControleFin.MultiTenancy;
using RassAppControleFin.Security;
using RassAppControleFin.SharedKernel.Results;
using Xunit;
namespace RassAppControleFin.IntegrationTests.Database;

[Collection(PostgresCollection.Name)]
public sealed class AccountStatementReadTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Statement_reconciles_actual_ledger_payments_reversal_transfer_pages_and_rls()
    {
        await using var db=fixture.CreateContext();
        var user=new User(DevelopmentSeed.Alice); var tenant=new Tenant(DevelopmentSeed.TenantA);
        var factory=new FinanceUnitFactory(db,new TenantTransactionFactory(db,tenant,user,Options.Create(new DatabaseOptions())),tenant,user);
        var handler=new FinanceMutationHandlers(factory,user,tenant);
        var store=new FinanceReadStore(db,factory,NullLogger<FinanceReadStore>.Instance);
        async Task<MutationReceipt> Run(IFinanceMutation command)
        {var result=await MediatRSend(command);Assert.True(result.IsSuccess,result.Error?.Code);return result.Value;}
        Task<Result<MutationReceipt>> MediatRSend(IFinanceMutation command)=>command switch
        {
            OpenAccountCommand c=>handler.Handle(c,default), CreateCategoryCommand c=>handler.Handle(c,default),
            CreateTransactionCommand c=>handler.Handle(c,default), CancelTransactionCommand c=>handler.Handle(c,default),
            TransferCommand c=>handler.Handle(c,default), CreateCardCommand c=>handler.Handle(c,default),
            CreateCreditCardPurchaseCommand c=>handler.Handle(c,default),PayCreditCardInvoiceCommand c=>handler.Handle(c,default),
            _=>throw new InvalidOperationException()
        };
        var a=await Run(new OpenAccountCommand(Guid.NewGuid(),"S21 "+Guid.NewGuid(),"BRL",1000));
        var b=await Run(new OpenAccountCommand(Guid.NewGuid(),"S21 "+Guid.NewGuid(),"BRL",200));
        var category=await Run(new CreateCategoryCommand(Guid.NewGuid(),"S21 "+Guid.NewGuid(),"Expense"));
        var expense=await Run(new CreateTransactionCommand(Guid.NewGuid(),a.ResourceId,category.ResourceId,100,"BRL","Expense","Posted",DateTimeOffset.UtcNow,"S21 expense",a.Version));
        var transfer=await Run(new TransferCommand(Guid.NewGuid(),a.ResourceId,b.ResourceId,50,"BRL",DateTimeOffset.UtcNow,"S21 transfer",expense.SourceVersion!.Value,b.Version));
        var reversal=await Run(new CancelTransactionCommand(Guid.NewGuid(),expense.ResourceId,expense.Version,transfer.SourceVersion!.Value));
        var card=await Run(new CreateCardCommand(Guid.NewGuid(),"S21 "+Guid.NewGuid(),"BRL",200,2,9,"Synthetic",null,a.ResourceId,null));
        await Run(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),card.ResourceId,card.Version,category.ResourceId,50,"BRL",DateTimeOffset.UtcNow,"S21 purchase",1));
        var invoices=await store.CreditCardInvoicesAsync(new(card.ResourceId),default);
        Assert.True(invoices.IsSuccess);
        var invoice=Assert.Single(invoices.Value.Items);
        var payment=new PayCreditCardInvoiceCommand(Guid.NewGuid(),invoice.Id,invoice.Version,a.ResourceId,
            reversal.SourceVersion!.Value,50,"BRL",DateTimeOffset.UtcNow,"S21 invoice payment");
        var receipt=await Run(payment); Assert.Equal(receipt,await Run(payment));
        await Run(new CreateTransactionCommand(Guid.NewGuid(),a.ResourceId,category.ResourceId,30,"BRL","Expense","Pending",DateTimeOffset.UtcNow.AddDays(4),"S21 future",receipt.SourceVersion!.Value));
        var from=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);var to=from.AddYears(100);
        var q=new AccountStatementQuery(a.ResourceId,from,to,PageSize:2);
        var result=await store.StatementAsync(q,default);Assert.True(result.IsSuccess,result.Error?.Code);var s=result.Value!;
        Assert.True(s.IsReconciled);Assert.Equal(900,s.Account.Balance);Assert.Equal(900,s.LedgerBalance);
        Assert.Equal(0,s.Totals.Expense);Assert.Equal(50,s.Totals.CardPayments);
        Assert.Equal(5,s.Entries.Total);Assert.Equal(2,s.Entries.Items.Count);Assert.Single(s.Pending);
        var second=await store.StatementAsync(q with{Page=2},default);
        Assert.Equal(s.Totals,second.Value!.Totals);Assert.Equal(s.ClosingBalance,second.Value.ClosingBalance);
        var incoming=await store.StatementAsync(q with{AccountId=b.ResourceId},default);
        Assert.Equal(250,incoming.Value!.LedgerBalance);Assert.Equal(0,incoming.Value.Totals.Income);Assert.Equal(50,incoming.Value.Totals.Inflows);
        var payments=await store.StatementAsync(q with{Kind="CardPayment"},default);
        Assert.Equal("S21 invoice payment",Assert.Single(payments.Value!.Entries.Items).Description);
        foreach(var (subject,tenantId) in new[]{(DevelopmentSeed.Bob,DevelopmentSeed.TenantA),(DevelopmentSeed.Carol,DevelopmentSeed.TenantB)})
        {
            await using var foreignDb=fixture.CreateContext();var foreignUser=new User(subject);var foreignTenant=new Tenant(tenantId);
            var foreignFactory=new FinanceUnitFactory(foreignDb,new TenantTransactionFactory(foreignDb,foreignTenant,foreignUser,Options.Create(new DatabaseOptions())),foreignTenant,foreignUser);
            var foreign=await new FinanceReadStore(foreignDb,foreignFactory,NullLogger<FinanceReadStore>.Instance).StatementAsync(q,default);
            Assert.True(foreign.IsSuccess,foreign.Error?.Code);Assert.Null(foreign.Value);
        }
    }
    private sealed record Tenant(Guid? TenantId):ITenantContext {public bool IsResolved=>true;}
    private sealed class User(string subject):IUserContext
    {
        public bool IsAuthenticated=>true;public string Subject=>subject;
        public IReadOnlySet<string> Permissions=>PermissionCatalog.ForRole("TenantAdmin");
    }
}
