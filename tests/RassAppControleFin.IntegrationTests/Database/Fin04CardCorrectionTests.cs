using RassAppControleFin.Application.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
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
public sealed class Fin04CardCorrectionTests(PostgresFixture fixture)
{
    [Theory]
    [InlineData(10,414.57,3014.57,11,2)]
    [InlineData(11,411.89,3011.89,11,27)]
    public async Task Nubank_cycles_accept_charges_above_limit_and_early_payment_without_double_debit(int purchaseMonth,decimal charge,decimal total,int payMonth,int payDay)
    {
        await using var c=new Case(fixture);var account=await c.Account(total);var category=await c.Category();var card=await c.Card();
        var purchase=Ok(await c.Handler.Handle(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),card.ResourceId,card.Version,category.ResourceId,
            2600,"BRL",new(2026,purchaseMonth,15,12,0,0,TimeSpan.Zero),"FIN04 synthetic",1),default));
        var invoice=await c.Invoice(card.ResourceId);Assert.Equal(2,invoice.ClosingDate.Day);Assert.Equal(9,invoice.DueDate.Day);
        Assert.Equal(purchaseMonth+1,invoice.Competence.Month);
        var cardState=await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId));
        Ok(await c.Handler.Handle(new AddCreditCardChargeCommand(Guid.NewGuid(),invoice.Id,invoice.Version,cardState.Version,"Interest",charge,"BRL","Synthetic charge"),default));
        invoice=await c.Invoice(card.ResourceId);Assert.Equal(total,invoice.TotalAmount);Assert.Equal(charge,invoice.ChargesAmount);
        var command=new PayCreditCardInvoiceCommand(Guid.NewGuid(),invoice.Id,invoice.Version,account.ResourceId,account.Version,total,"BRL",
            new(2026,payMonth,payDay,12,0,0,TimeSpan.Zero),"FIN04 synthetic payment");
        var receipt=Ok(await c.Handler.Handle(command,default));Assert.Equal(receipt,Ok(await c.Handler.Handle(command,default)));
        invoice=await c.Invoice(card.ResourceId);Assert.Equal("Paid",invoice.Status);Assert.Equal(total,invoice.PaidAmount);Assert.Equal(charge,invoice.ChargesPaidAmount);
        Assert.Equal(0,(await c.Read(db=>db.Accounts.AsNoTracking().SingleAsync(x=>x.Id==account.ResourceId))).Balance);
        Assert.Equal(0,(await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId))).Outstanding);
        var payments=await c.Read(db=>db.Database.SqlQuery<decimal>($"SELECT \"Delta\" AS \"Value\" FROM app.\"LedgerEntries\" WHERE \"AccountId\"={account.ResourceId} AND \"Kind\"='CardPayment'").ToListAsync());
        Assert.Equal(-total,Assert.Single(payments));
        var persistedPurchase=await c.Read(db=>db.CreditCardPurchases.AsNoTracking().SingleAsync(x=>x.Id==purchase.ResourceId));Assert.Equal(2600,persistedPurchase.Amount);
    }
    [Fact]
    public async Task Partial_payments_refresh_versions_and_preserve_exact_principal_allocation()
    {
        await using var c=new Case(fixture);var a=await c.Account(3014.57m);var cat=await c.Category();var card=await c.Card();
        Ok(await c.Handler.Handle(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),card.ResourceId,card.Version,cat.ResourceId,2600,"BRL",new(2026,10,15,12,0,0,TimeSpan.Zero),"Synthetic",1),default));
        var i=await c.Invoice(card.ResourceId);var current=await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId));
        Ok(await c.Handler.Handle(new AddCreditCardChargeCommand(Guid.NewGuid(),i.Id,i.Version,current.Version,"Interest",414.57m,"BRL","Synthetic"),default));i=await c.Invoice(card.ResourceId);
        Ok(await c.Handler.Handle(new PayCreditCardInvoiceCommand(Guid.NewGuid(),i.Id,i.Version,a.ResourceId,a.Version,2600,"BRL",new(2026,11,2,12,0,0,TimeSpan.Zero),"Synthetic partial"),default));
        i=await c.Invoice(card.ResourceId);Assert.Equal(414.57m,i.OpenAmount);
        Assert.Equal(0,(await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId))).Outstanding);
        Assert.Equal(0,i.ChargesPaidAmount);
        var stale=await c.Handler.Handle(new PayCreditCardInvoiceCommand(Guid.NewGuid(),i.Id,i.Version,a.ResourceId,a.Version,414.57m,"BRL",new(2026,11,2,12,0,0,TimeSpan.Zero),"Synthetic stale"),default);
        Assert.Equal("VERSION_CONFLICT",stale.Error?.Code);
        var account=await c.Read(db=>db.Accounts.AsNoTracking().SingleAsync(x=>x.Id==a.ResourceId));
        Ok(await c.Handler.Handle(new PayCreditCardInvoiceCommand(Guid.NewGuid(),i.Id,i.Version,a.ResourceId,account.Version,414.57m,"BRL",new(2026,11,2,12,0,0,TimeSpan.Zero),"Synthetic final"),default));
        Assert.Equal(0,(await c.Invoice(card.ResourceId)).OpenAmount);
        Assert.Equal(0,(await c.Read(db=>db.Accounts.AsNoTracking().SingleAsync(x=>x.Id==a.ResourceId))).Balance);
    }
    [Fact]
    public async Task Unpaid_purchase_edit_and_logical_cancel_preserve_installment_ids_and_audit()
    {
        await using var c=new Case(fixture);var cat=await c.Category();var card=await c.Card();
        var p=Ok(await c.Handler.Handle(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),card.ResourceId,card.Version,cat.ResourceId,90,"BRL",new(2026,10,15,12,0,0,TimeSpan.Zero),"Synthetic",3),default));
        var parts=await c.Read(db=>db.CreditCardInstallments.AsNoTracking().Where(x=>x.PurchaseId==p.ResourceId).OrderBy(x=>x.Number).ToListAsync());
        var purchase=await c.Read(db=>db.CreditCardPurchases.AsNoTracking().SingleAsync(x=>x.Id==p.ResourceId));var current=await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId));
        Ok(await c.Handler.Handle(new UpdateCreditCardPurchaseCommand(Guid.NewGuid(),purchase.Id,purchase.Version,current.Version,cat.ResourceId,100,"BRL",new(2026,11,15,12,0,0,TimeSpan.Zero),"Edited","Synthetic correction"),default));
        var edited=await c.Read(db=>db.CreditCardInstallments.AsNoTracking().Where(x=>x.PurchaseId==p.ResourceId).OrderBy(x=>x.Number).ToListAsync());
        Assert.Equal(parts.Select(x=>x.Id),edited.Select(x=>x.Id));Assert.Equal(new[]{33.34m,33.33m,33.33m},edited.Select(x=>x.Amount));
        purchase=await c.Read(db=>db.CreditCardPurchases.AsNoTracking().SingleAsync(x=>x.Id==p.ResourceId));current=await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId));
        var command=new CancelCreditCardPurchaseCommand(Guid.NewGuid(),purchase.Id,purchase.Version,current.Version,"Synthetic removal");
        var result=Ok(await c.Handler.Handle(command,default));Assert.Equal(result,Ok(await c.Handler.Handle(command,default)));
        Assert.True((await c.Read(db=>db.CreditCardPurchases.AsNoTracking().SingleAsync(x=>x.Id==p.ResourceId))).IsCancelled);
        Assert.All(await c.Read(db=>db.CreditCardInstallments.AsNoTracking().Where(x=>x.PurchaseId==p.ResourceId).ToListAsync()),x=>Assert.Equal("Cancelled",x.Status));
        Assert.NotEmpty(await c.Read(db=>db.Set<CreditCardAdjustment>().AsNoTracking().Where(x=>x.PurchaseId==p.ResourceId).ToListAsync()));
        Assert.Equal(0,(await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId))).Outstanding);
    }
    [Fact]
    public async Task Paid_purchase_credit_keeps_the_paid_invoice_and_bank_ledger_unchanged()
    {
        await using var c=new Case(fixture);var a=await c.Account(2600);var cat=await c.Category();var card=await c.Card();
        var p=Ok(await c.Handler.Handle(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),card.ResourceId,card.Version,cat.ResourceId,2600,"BRL",new(2026,10,15,12,0,0,TimeSpan.Zero),"Synthetic old",1),default));
        var paid=await c.Invoice(card.ResourceId);Ok(await c.Handler.Handle(new PayCreditCardInvoiceCommand(Guid.NewGuid(),paid.Id,paid.Version,a.ResourceId,a.Version,2600,"BRL",new(2026,11,2,12,0,0,TimeSpan.Zero),"Synthetic"),default));
        paid=await c.Invoice(card.ResourceId);var current=await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId));
        Ok(await c.Handler.Handle(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),card.ResourceId,current.Version,cat.ResourceId,800,"BRL",new(2026,11,15,12,0,0,TimeSpan.Zero),"Synthetic future",1),default));
        var target=await c.Read(db=>db.CreditCardInvoices.AsNoTracking().SingleAsync(x=>x.CardId==card.ResourceId&&x.Id!=paid.Id));
        var purchase=await c.Read(db=>db.CreditCardPurchases.AsNoTracking().SingleAsync(x=>x.Id==p.ResourceId));current=await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId));
        Ok(await c.Handler.Handle(new UpdateCreditCardPurchaseCommand(Guid.NewGuid(),purchase.Id,purchase.Version,current.Version,cat.ResourceId,2500,"BRL",new(2026,10,15,12,0,0,TimeSpan.Zero),"Corrected","Future credit",target.Id,target.Version),default));
        var history=await c.Read(db=>db.CreditCardInvoices.AsNoTracking().SingleAsync(x=>x.Id==paid.Id));Assert.Equal(paid.Version,history.Version);Assert.Equal(paid.TotalAmount,history.TotalAmount);Assert.Equal(paid.PaidAmount,history.PaidAmount);
        Assert.Equal(700,(await c.Read(db=>db.CreditCardInvoices.AsNoTracking().SingleAsync(x=>x.Id==target.Id))).TotalAmount);
        Assert.Equal(0,(await c.Read(db=>db.Accounts.AsNoTracking().SingleAsync(x=>x.Id==a.ResourceId))).Balance);
        Assert.Equal(2600,(await c.Read(db=>db.CreditCardInstallments.AsNoTracking().SingleAsync(x=>x.PurchaseId==p.ResourceId))).Amount);
        purchase=await c.Read(db=>db.CreditCardPurchases.AsNoTracking().SingleAsync(x=>x.Id==p.ResourceId));
        current=await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId));
        target=await c.Read(db=>db.CreditCardInvoices.AsNoTracking().SingleAsync(x=>x.Id==target.Id));
        Ok(await c.Handler.Handle(new UpdateCreditCardPurchaseCommand(Guid.NewGuid(),purchase.Id,purchase.Version,current.Version,cat.ResourceId,2400,"BRL",
            new(2026,10,15,12,0,0,TimeSpan.Zero),"Corrected again","Incremental future credit",target.Id,target.Version),default));
        Assert.Equal(600,(await c.Read(db=>db.CreditCardInvoices.AsNoTracking().SingleAsync(x=>x.Id==target.Id))).TotalAmount);
        Assert.Equal(600,(await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId))).Outstanding);
        Assert.Equal(2600,(await c.Read(db=>db.CreditCardInvoices.AsNoTracking().SingleAsync(x=>x.Id==paid.Id))).PaidAmount);
    }
    [Fact]
    public async Task Rejected_purchase_increase_rolls_back_invoice_tracking_and_does_not_create_adjustments()
    {
        await using var c=new Case(fixture);var cat=await c.Category();var card=await c.Card();
        var p=Ok(await c.Handler.Handle(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),card.ResourceId,card.Version,cat.ResourceId,2000,"BRL",new(2026,11,15,12,0,0,TimeSpan.Zero),"Synthetic",1),default));
        var purchase=await c.Read(db=>db.CreditCardPurchases.AsNoTracking().SingleAsync(x=>x.Id==p.ResourceId));var current=await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId));
        var result=await c.Handler.Handle(new UpdateCreditCardPurchaseCommand(Guid.NewGuid(),purchase.Id,purchase.Version,current.Version,cat.ResourceId,3000,"BRL",new(2026,11,15,12,0,0,TimeSpan.Zero),"Too large","Synthetic",null,null),default);
        Assert.Equal("CARD_LIMIT_EXCEEDED",result.Error?.Code);Assert.Equal(2000,(await c.Invoice(card.ResourceId)).TotalAmount);
        Assert.Equal(2000,(await c.Read(db=>db.CreditCardPurchases.AsNoTracking().SingleAsync(x=>x.Id==p.ResourceId))).Amount);
        Assert.Empty(await c.Read(db=>db.Set<CreditCardAdjustment>().AsNoTracking().Where(x=>x.CardId==card.ResourceId).ToListAsync()));
    }
    [Fact]
    public async Task Adjustment_acl_is_append_only_and_other_users_cannot_read_or_reference_it()
    {
        await using var c=new Case(fixture);var cat=await c.Category();var card=await c.Card();
        Ok(await c.Handler.Handle(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),card.ResourceId,card.Version,cat.ResourceId,100,"BRL",new(2026,11,15,12,0,0,TimeSpan.Zero),"Synthetic",1),default));
        var invoice=await c.Invoice(card.ResourceId);var current=await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId));
        var charge=Ok(await c.Handler.Handle(new AddCreditCardChargeCommand(Guid.NewGuid(),invoice.Id,invoice.Version,current.Version,"Fee",10,"BRL","Synthetic"),default));
        await using(var other=new Case(fixture,DevelopmentSeed.Bob)){
            Assert.Empty(await other.Read(db=>db.Set<CreditCardAdjustment>().AsNoTracking().Where(x=>x.Id==charge.ResourceId).ToListAsync()));
            var denied=await other.Handler.Handle(new CorrectCreditCardChargeCommand(Guid.NewGuid(),charge.ResourceId,invoice.Version,current.Version,0,"Wrong user"),default);
            Assert.Equal("RESOURCE_NOT_FOUND",denied.Error?.Code);
        }
        var eventType=await c.Read(db=>db.Database.SqlQuery<string>($"SELECT \"EventType\" AS \"Value\" FROM app.\"FinancialOutbox\" WHERE \"OperationId\"={charge.OperationId}").SingleAsync());
        Assert.Equal("MaintainResourceCommand",eventType);
        var auditAction=await c.Read(db=>db.Database.SqlQuery<string>($"SELECT \"Action\" AS \"Value\" FROM app.\"AuditEntries\" WHERE \"ResourceId\"={charge.ResourceId}").SingleAsync());
        Assert.Equal("AddCreditCardChargeCommand",auditAction);
        await using var scope=await c.Scope();
        var exception=await Assert.ThrowsAsync<PostgresException>(()=>c.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE app.\"CreditCardAdjustments\" SET \"Reason\"='forbidden' WHERE \"Id\"={charge.ResourceId}"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege,exception.SqlState);
    }
    [Fact]
    public async Task Concurrent_full_payments_with_distinct_ids_debit_only_once()
    {
        await using var c=new Case(fixture);var account=await c.Account(3011.89m);var cat=await c.Category();var card=await c.Card();
        Ok(await c.Handler.Handle(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),card.ResourceId,card.Version,cat.ResourceId,2600,"BRL",new(2026,11,15,12,0,0,TimeSpan.Zero),"Synthetic",1),default));
        var invoice=await c.Invoice(card.ResourceId);var current=await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId));
        Ok(await c.Handler.Handle(new AddCreditCardChargeCommand(Guid.NewGuid(),invoice.Id,invoice.Version,current.Version,"Interest",411.89m,"BRL","Synthetic"),default));invoice=await c.Invoice(card.ResourceId);
        await using var first=new Case(fixture,independent:true);await using var second=new Case(fixture,independent:true);
        var command=new PayCreditCardInvoiceCommand(Guid.NewGuid(),invoice.Id,invoice.Version,account.ResourceId,account.Version,3011.89m,"BRL",new(2026,11,27,12,0,0,TimeSpan.Zero),"Synthetic concurrent");
        var results=await Task.WhenAll(first.Handler.Handle(command,default),second.Handler.Handle(command with{OperationId=Guid.NewGuid()},default));
        Assert.Single(results,x=>x.IsSuccess);Assert.Single(results,x=>!x.IsSuccess);
        Assert.Equal(0,(await c.Read(db=>db.Accounts.AsNoTracking().SingleAsync(x=>x.Id==account.ResourceId))).Balance);
        Assert.Equal(3011.89m,(await c.Invoice(card.ResourceId)).PaidAmount);
    }
    [Fact]
    public async Task Legacy_unclassified_totals_block_payment_and_double_counting_charges_without_touching_bank_balance()
    {
        await using var c=new Case(fixture);var account=await c.Account(3011.89m);var category=await c.Category();var card=await c.Card();
        Ok(await c.Handler.Handle(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),card.ResourceId,card.Version,category.ResourceId,2600,"BRL",new(2026,11,15,12,0,0,TimeSpan.Zero),"Synthetic legacy",1),default));
        var invoice=await c.Invoice(card.ResourceId);
        await using(var scope=await c.Scope()){
            await c.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE app.\"CreditCardInvoices\" SET \"TotalAmount\"=3011.89 WHERE \"Id\"={invoice.Id}");
            Assert.True((await scope.CommitAsync(default)).IsSuccess);
        }
        invoice=await c.Invoice(card.ResourceId);var current=await c.Read(db=>db.CreditCards.AsNoTracking().SingleAsync(x=>x.Id==card.ResourceId));
        var payment=await c.Handler.Handle(new PayCreditCardInvoiceCommand(Guid.NewGuid(),invoice.Id,invoice.Version,account.ResourceId,account.Version,3011.89m,"BRL",new(2026,11,27,12,0,0,TimeSpan.Zero),"Synthetic rejected"),default);
        Assert.Equal("CARD_RECONCILIATION_REQUIRED",payment.Error?.Code);
        var charge=await c.Handler.Handle(new AddCreditCardChargeCommand(Guid.NewGuid(),invoice.Id,invoice.Version,current.Version,"Interest",411.89m,"BRL","Do not duplicate embedded interest"),default);
        Assert.Equal("CARD_RECONCILIATION_REQUIRED",charge.Error?.Code);
        Assert.Equal(3011.89m,(await c.Read(db=>db.Accounts.AsNoTracking().SingleAsync(x=>x.Id==account.ResourceId))).Balance);
        Assert.Equal(0,(await c.Invoice(card.ResourceId)).PaidAmount);
        Assert.Empty(await c.Read(db=>db.Set<CreditCardAdjustment>().AsNoTracking().Where(x=>x.CardId==card.ResourceId).ToListAsync()));
    }    private static MutationReceipt Ok(Result<MutationReceipt> r){Assert.True(r.IsSuccess,r.Error?.Code);return r.Value;}
    private sealed class Case:IAsyncDisposable
    {
        public readonly AppDbContext Db;public readonly FinanceMutationHandlers Handler;private readonly TenantTransactionFactory _transactions;
        public Case(PostgresFixture fixture,string subject=DevelopmentSeed.Alice,bool independent=false)
        {
            Db=independent?new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(fixture.RuntimeConnection){Pooling=false}.ConnectionString).Options):fixture.CreateContext();
            var tenant=new Tenant(DevelopmentSeed.TenantA);var user=new User(subject);_transactions=new(Db,tenant,user,Options.Create(new DatabaseOptions()));
            Handler=new(new FinanceUnitFactory(Db,_transactions,tenant,user),user,tenant);
        }
        public async Task<MutationReceipt> Account(decimal balance)=>Ok(await Handler.Handle(new OpenAccountCommand(Guid.NewGuid(),"FIN04 "+Guid.NewGuid().ToString("N"),"BRL",balance),default));
        public async Task<MutationReceipt> Category()=>Ok(await Handler.Handle(new CreateCategoryCommand(Guid.NewGuid(),"FIN04 "+Guid.NewGuid().ToString("N"),"Expense"),default));
        public async Task<MutationReceipt> Card()=>Ok(await Handler.Handle(new CreateCardCommand(Guid.NewGuid(),"FIN04 "+Guid.NewGuid().ToString("N"),"BRL",2600,2,9,"Synthetic",null,null,null),default));
        public async Task<ITenantTransaction> Scope(){var s=await _transactions.BeginAsync(default);Assert.True(s.IsSuccess,s.Error?.Code);return s.Value;}
        public async Task<T> Read<T>(Func<AppDbContext,Task<T>> read){await using var s=await Scope();return await read(Db);}
        public Task<CreditCardInvoice> Invoice(Guid cardId)=>Read(db=>db.CreditCardInvoices.AsNoTracking().SingleAsync(x=>x.CardId==cardId));
        public ValueTask DisposeAsync()=>Db.DisposeAsync();
    }
    private sealed record Tenant(Guid? TenantId):ITenantContext {public bool IsResolved=>TenantId is not null;}
    private sealed class User(string subject):IUserContext
    {public bool IsAuthenticated=>true;public string Subject=>subject;public IReadOnlySet<string> Permissions{get;}=new HashSet<string>{RassAppControleFin.Security.Permissions.AccountsRead,RassAppControleFin.Security.Permissions.AccountsWrite,RassAppControleFin.Security.Permissions.CategoriesRead,RassAppControleFin.Security.Permissions.CategoriesWrite,RassAppControleFin.Security.Permissions.CreditCardsRead,RassAppControleFin.Security.Permissions.CreditCardsWrite};}
}
