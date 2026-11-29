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
public sealed class Fin04InvoiceCorrectionTests
{
    [Theory]
    [InlineData(414.57,3014.57,2026,10,15,2026,11,2,2026,11,9)]
    [InlineData(411.89,3011.89,2026,11,15,2026,12,2,2026,12,9)]
    public async Task Nubank_interest_above_limit_is_payable_without_increasing_purchase_limit(decimal fee,decimal total,
        int year,int month,int day,int by,int bm,int bd,int dy,int dm,int dd)
    {
        var c=new Case(total);
        var purchase=await c.Purchase(2600,new(year,month,day));
        var invoice=Assert.Single(c.Unit.Invoices.Values);
        Assert.Equal(new DateOnly(by,bm,bd),invoice.ClosingDate);Assert.Equal(new DateOnly(dy,dm,dd),invoice.DueDate);
        await c.Fee(invoice,fee);
        Assert.Equal(2600,c.Unit.Card.Outstanding);Assert.Equal(0,c.Unit.Card.AvailableLimit);Assert.Equal(total,invoice.TotalAmount);
        var command=c.Payment(invoice,total,new DateTimeOffset(2026,month==10?11:11,month==10?2:27,12,0,0,TimeSpan.Zero));
        var paid=await c.Handler.Handle(command,default);Assert.True(paid.IsSuccess,paid.Error?.Code);
        var replay=await c.Handler.Handle(command,default);Assert.True(replay.IsSuccess);
        Assert.Equal(0,c.Unit.Account.Balance);Assert.Equal(0,c.Unit.Card.Outstanding);Assert.Equal(2600,c.Unit.Card.AvailableLimit);
        Assert.Equal("Paid",invoice.Status);Assert.Equal(fee,invoice.ChargesPaidAmount);Assert.Single(c.Unit.Entries);
        Assert.Equal(-total,c.Unit.Entries[0]);Assert.Single(c.Unit.Movements,x=>x.Kind=="Payment");
        Assert.Equal(2600,c.Unit.Purchases[purchase.ResourceId].Amount);
    }
    [Fact]
    public async Task November_partial_2600_then_41457_settles_principal_and_charges_exactly()
    {
        var c=new Case(3014.57m);await c.Purchase(2600,new(2026,10,15));var invoice=Assert.Single(c.Unit.Invoices.Values);
        await c.Fee(invoice,414.57m);
        Assert.True((await c.Handler.Handle(c.Payment(invoice,2600,new(2026,11,2,12,0,0,TimeSpan.Zero)),default)).IsSuccess);
        Assert.Equal(414.57m,invoice.OpenAmount);Assert.Equal(0,c.Unit.Card.Outstanding);Assert.Equal(2600,c.Unit.Card.AvailableLimit);Assert.Equal(0,invoice.ChargesPaidAmount);
        Assert.True((await c.Handler.Handle(c.Payment(invoice,414.57m,new(2026,11,2,12,0,0,TimeSpan.Zero)),default)).IsSuccess);
        Assert.Equal(0,c.Unit.Account.Balance);Assert.Equal(0,invoice.OpenAmount);Assert.Equal(0,c.Unit.Card.Outstanding);
        Assert.Equal(2,c.Unit.Entries.Count);Assert.Equal(-3014.57m,c.Unit.Entries.Sum());
    }
    [Fact]
    public async Task Editing_unpaid_installments_recalculates_exact_cents_and_logical_cancel_keeps_audit()
    {
        var c=new Case(1000);var created=await c.Purchase(90,new(2026,10,15),3);
        var purchase=c.Unit.Purchases[created.ResourceId];var ids=c.Unit.Parts.Select(x=>x.Id).ToArray();
        var edit=new UpdateCreditCardPurchaseCommand(Guid.NewGuid(),purchase.Id,purchase.Version,c.Unit.Card.Version,c.Unit.Category.Id,
            100,"BRL",new(2026,11,15,12,0,0,TimeSpan.Zero),"Corrected synthetic purchase","Corrected amount and day");
        var result=await c.Handler.Handle(edit,default);Assert.True(result.IsSuccess,result.Error?.Code);
        Assert.Equal(100,c.Unit.Card.Outstanding);Assert.Equal(new[]{33.34m,33.33m,33.33m},c.Unit.Parts.Select(x=>x.Amount));
        Assert.Equal(ids,c.Unit.Parts.Select(x=>x.Id));Assert.Equal(100,c.Unit.Invoices.Values.Sum(x=>x.TotalAmount));
        var cancel=new CancelCreditCardPurchaseCommand(Guid.NewGuid(),purchase.Id,purchase.Version,c.Unit.Card.Version,"Synthetic cancellation");
        Assert.True((await c.Handler.Handle(cancel,default)).IsSuccess);Assert.True(purchase.IsCancelled);
        Assert.All(c.Unit.Parts,x=>Assert.Equal("Cancelled",x.Status));Assert.Equal(0,c.Unit.Card.Outstanding);
        Assert.Equal(0,c.Unit.Invoices.Values.Sum(x=>x.TotalAmount));Assert.NotEmpty(c.Unit.Adjustments);Assert.Empty(c.Unit.Entries);
    }
    [Fact]
    public async Task Paid_purchase_correction_credits_an_unpaid_invoice_without_rewriting_paid_history()
    {
        var c=new Case(2600);var old=await c.Purchase(2600,new(2026,10,15));var paid=Assert.Single(c.Unit.Invoices.Values);
        Assert.True((await c.Handler.Handle(c.Payment(paid,2600,new(2026,11,2,12,0,0,TimeSpan.Zero)),default)).IsSuccess);
        await c.Purchase(800,new(2026,11,15));var target=c.Unit.Invoices.Values.Single(x=>x.Id!=paid.Id);
        var original=c.Unit.Purchases[old.ResourceId];var paidVersion=paid.Version;
        var edit=new UpdateCreditCardPurchaseCommand(Guid.NewGuid(),original.Id,original.Version,c.Unit.Card.Version,c.Unit.Category.Id,
            2500,"BRL",new(2026,10,15,12,0,0,TimeSpan.Zero),"Corrected historical purchase","Approved credit",target.Id,target.Version);
        var result=await c.Handler.Handle(edit,default);Assert.True(result.IsSuccess,result.Error?.Code);
        Assert.Equal(2600,paid.TotalAmount);Assert.Equal(2600,paid.PaidAmount);Assert.Equal(paidVersion,paid.Version);
        Assert.Equal(2600,c.Unit.Parts.Single(x=>x.PurchaseId==original.Id).Amount);
        Assert.Equal(700,target.TotalAmount);Assert.Equal(700,c.Unit.Card.Outstanding);Assert.Equal(0,c.Unit.Account.Balance);
        var audit=Assert.Single(c.Unit.Adjustments,x=>x.SourceInvoiceId==paid.Id && x.InvoiceId==target.Id && x.Amount==-100);
        using var snapshot=JsonDocument.Parse(audit.SnapshotJson);
        Assert.Equal(2600,snapshot.RootElement.GetProperty("Before").GetProperty("Amount").GetDecimal());
        Assert.Equal(2500,snapshot.RootElement.GetProperty("After").GetProperty("Amount").GetDecimal());
        Assert.Equal(2600,snapshot.RootElement.GetProperty("After").GetProperty("Installments")[0].GetProperty("Amount").GetDecimal());
    }
    [Fact]
    public async Task Paid_purchase_logical_cancellation_uses_explicit_future_credit_and_preserves_payments()
    {
        var c=new Case(2600);var old=await c.Purchase(2600,new(2026,10,15));var paid=Assert.Single(c.Unit.Invoices.Values);
        Assert.True((await c.Handler.Handle(c.Payment(paid,2600,new(2026,11,2,12,0,0,TimeSpan.Zero)),default)).IsSuccess);
        await c.Purchase(2600,new(2026,11,15));var target=c.Unit.Invoices.Values.Single(x=>x.Id!=paid.Id);
        var purchase=c.Unit.Purchases[old.ResourceId];
        var command=new CancelCreditCardPurchaseCommand(Guid.NewGuid(),purchase.Id,purchase.Version,c.Unit.Card.Version,"Approved credit",target.Id,target.Version);
        var result=await c.Handler.Handle(command,default);Assert.True(result.IsSuccess,result.Error?.Code);
        Assert.True(purchase.IsCancelled);Assert.Equal(2600,paid.PaidAmount);Assert.Equal(2600,paid.TotalAmount);
        Assert.Equal(0,target.TotalAmount);Assert.Equal(0,c.Unit.Card.Outstanding);Assert.Single(c.Unit.Entries);
        Assert.Equal("Scheduled",c.Unit.Parts.Single(x=>x.PurchaseId==purchase.Id).Status);
    }
    [Fact]
    public async Task Fees_are_corrected_by_append_only_deltas_without_changing_the_credit_limit()
    {
        var c=new Case(4000);await c.Purchase(2600,new(2026,10,15));var invoice=Assert.Single(c.Unit.Invoices.Values);
        var fee=await c.Fee(invoice,414.57m);
        var correction=new CorrectCreditCardChargeCommand(Guid.NewGuid(),fee.ResourceId,invoice.Version,c.Unit.Card.Version,400,"Corrected fee");
        Assert.True((await c.Handler.Handle(correction,default)).IsSuccess);
        Assert.Equal(3000,invoice.TotalAmount);Assert.Equal(400,invoice.ChargesAmount);Assert.Equal(2600,c.Unit.Card.Outstanding);
        Assert.Equal(414.57m,c.Unit.Adjustments.Single(x=>x.Id==fee.ResourceId).Amount);
        Assert.Contains(c.Unit.Adjustments,x=>x.OriginalAdjustmentId==fee.ResourceId && x.Amount==-14.57m);
        Assert.True((await c.Handler.Handle(new CorrectCreditCardChargeCommand(Guid.NewGuid(),fee.ResourceId,invoice.Version,
            c.Unit.Card.Version,0,"Remove incorrect fee"),default)).IsSuccess);
        Assert.Equal(2600,invoice.TotalAmount);Assert.Equal(0,invoice.ChargesAmount);Assert.Empty(c.Unit.Entries);
    }
    [Fact]
    public async Task Stale_purchase_version_and_unconfirmed_paid_history_changes_are_rejected()
    {
        var c=new Case(2600);var p=await c.Purchase(2600,new(2026,10,15));var invoice=Assert.Single(c.Unit.Invoices.Values);
        Assert.True((await c.Handler.Handle(c.Payment(invoice,2600,new(2026,11,2,12,0,0,TimeSpan.Zero)),default)).IsSuccess);
        var original=c.Unit.Purchases[p.ResourceId];
        var stale=await c.Handler.Handle(new CancelCreditCardPurchaseCommand(Guid.NewGuid(),original.Id,99,c.Unit.Card.Version,"Synthetic"),default);
        Assert.Equal("VERSION_CONFLICT",stale.Error?.Code);
        var missingTarget=await c.Handler.Handle(new CancelCreditCardPurchaseCommand(Guid.NewGuid(),original.Id,original.Version,c.Unit.Card.Version,"Synthetic"),default);
        Assert.Equal("ADJUSTMENT_INVOICE_REQUIRED",missingTarget.Error?.Code);Assert.False(original.IsCancelled);Assert.Empty(c.Unit.Adjustments);
    }
    [Fact]
    public async Task Principal_settlement_releases_purchase_limit_but_unpaid_fees_prevent_archiving()
    {
        var c=new Case(3014.57m);await c.Purchase(2600,new(2026,10,15));var i=Assert.Single(c.Unit.Invoices.Values);await c.Fee(i,414.57m);
        Assert.True((await c.Handler.Handle(c.Payment(i,2600,new(2026,11,2,12,0,0,TimeSpan.Zero)),default)).IsSuccess);
        Assert.Equal(0,c.Unit.Card.Outstanding);Assert.Equal(2600,c.Unit.Card.AvailableLimit);Assert.Equal(414.57m,i.OpenAmount);
        var refused=await c.Handler.Handle(new MaintainResourceCommand(Guid.NewGuid(),"card",c.Unit.Card.Id,c.Unit.Card.Version,"Synthetic",true),default);
        Assert.Equal("CARD_STATE_INVALID",refused.Error?.Code);Assert.False(c.Unit.Card.IsArchived);
        var previousVersion=c.Unit.Card.Version;
        Assert.True((await c.Handler.Handle(c.Payment(i,414.57m,new(2026,11,2,12,0,0,TimeSpan.Zero)),default)).IsSuccess);
        Assert.True(c.Unit.Card.Version>previousVersion);Assert.Equal(414.57m,i.ChargesPaidAmount);
    }
    [Fact]
    public async Task Repeated_fee_operation_is_idempotent_and_changed_payload_is_rejected()
    {
        var c=new Case(4000);await c.Purchase(2600,new(2026,11,15));var i=Assert.Single(c.Unit.Invoices.Values);
        var command=new AddCreditCardChargeCommand(Guid.NewGuid(),i.Id,i.Version,c.Unit.Card.Version,"Interest",411.89m,"BRL","Synthetic");
        var first=await c.Handler.Handle(command,default);Assert.True(first.IsSuccess);
        Assert.Equal(first.Value,(await c.Handler.Handle(command,default)).Value);Assert.Single(c.Unit.Adjustments);
        var reused=await c.Handler.Handle(command with {Amount=500m},default);Assert.Equal("OPERATION_REUSED",reused.Error?.Code);
        Assert.Equal(3011.89m,i.TotalAmount);Assert.Single(c.Unit.Adjustments);Assert.Empty(c.Unit.Entries);
    }
    [Theory]
    [InlineData(1,11)] [InlineData(2,11)] [InlineData(3,12)]
    public async Task Closing_day_two_assigns_civil_purchase_day_to_the_expected_invoice(int day,int month)
    {
        var c=new Case(1000);await c.Purchase(100,new(2026,11,day));
        Assert.Equal(month,Assert.Single(c.Unit.Invoices.Values).Competence.Month);
    }
    [Fact]
    public async Task Paying_old_interest_does_not_release_principal_from_the_next_invoice()
    {
        var c=new Case(3014.57m);await c.Purchase(2600,new(2026,10,15));var november=Assert.Single(c.Unit.Invoices.Values);await c.Fee(november,414.57m);
        Assert.True((await c.Handler.Handle(c.Payment(november,2600,new(2026,11,2,12,0,0,TimeSpan.Zero)),default)).IsSuccess);
        await c.Purchase(2600,new(2026,11,15));Assert.Equal(2600,c.Unit.Card.Outstanding);
        Assert.True((await c.Handler.Handle(c.Payment(november,414.57m,new(2026,11,2,12,0,0,TimeSpan.Zero)),default)).IsSuccess);
        Assert.Equal(2600,c.Unit.Card.Outstanding);Assert.Equal(0,c.Unit.Card.AvailableLimit);
        Assert.Equal(2600,c.Unit.Invoices.Values.Single(x=>x.Id!=november.Id).OpenAmount);
        Assert.Equal("Paid",november.Status);Assert.Equal(0,c.Unit.Account.Balance);
    }    [Fact]
    public async Task Repeated_paid_purchase_corrections_apply_only_incremental_differences()
    {
        var c=new Case(100);var old=await c.Purchase(100,new(2026,10,15));var paid=Assert.Single(c.Unit.Invoices.Values);
        Assert.True((await c.Handler.Handle(c.Payment(paid,100,new(2026,11,2,12,0,0,TimeSpan.Zero)),default)).IsSuccess);
        await c.Purchase(200,new(2026,11,15));var target=c.Unit.Invoices.Values.Single(x=>x.Id!=paid.Id);
        var purchase=c.Unit.Purchases[old.ResourceId];
        foreach(var corrected in new[]{90m,80m}) {
            var result=await c.Handler.Handle(new UpdateCreditCardPurchaseCommand(Guid.NewGuid(),purchase.Id,purchase.Version,c.Unit.Card.Version,
                c.Unit.Category.Id,corrected,"BRL",new(2026,10,15,12,0,0,TimeSpan.Zero),"Corrected","Incremental correction",target.Id,target.Version),default);
            Assert.True(result.IsSuccess,result.Error?.Code);
        }
        Assert.Equal(180,target.TotalAmount);Assert.Equal(180,c.Unit.Card.Outstanding);
        Assert.True((await c.Handler.Handle(new CancelCreditCardPurchaseCommand(Guid.NewGuid(),purchase.Id,purchase.Version,c.Unit.Card.Version,
            "Cancel remaining purchase value",target.Id,target.Version),default)).IsSuccess);
        Assert.Equal(100,target.TotalAmount);Assert.Equal(100,c.Unit.Card.Outstanding);
        Assert.Equal(new[]{-10m,-10m,-80m},c.Unit.Adjustments.Where(x=>x.SourceInvoiceId==paid.Id).Select(x=>x.Amount));
        Assert.Equal(100,paid.TotalAmount);Assert.Equal(100,paid.PaidAmount);Assert.Single(c.Unit.Entries);
    }
    private sealed class Case
    {
        public readonly CardUnit Unit;public readonly FinanceMutationHandlers Handler;
        public Case(decimal bankBalance)
        {
            var proxy=DispatchProxy.Create<IFinanceUnit,CardUnit>();Unit=(CardUnit)proxy;Unit.Interface=proxy;var tenant=Guid.NewGuid();
            Unit.Account=Account.Open(Guid.NewGuid(),tenant,"synthetic","Bank",Money.Create(bankBalance,"BRL",true),DateTimeOffset.UtcNow);
            Unit.Category=Category.Create(Guid.NewGuid(),tenant,"synthetic","Synthetic",FinancialFlow.Expense,DateTimeOffset.UtcNow);
            Unit.Card=CreditCard.Create(Guid.NewGuid(),tenant,"synthetic","Nubank synthetic",Money.Create(2600,"BRL"),2,9,DateTimeOffset.UtcNow);
            Handler=new(new Factory(proxy),new User(),new Tenant(tenant));
        }
        public async Task<MutationReceipt> Purchase(decimal amount,DateOnly date,int installments=1)
        {
            var result=await Handler.Handle(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),Unit.Card.Id,Unit.Card.Version,Unit.Category.Id,
                amount,"BRL",new(date.ToDateTime(new TimeOnly(12,0)),TimeSpan.Zero),"Synthetic purchase",installments),default);
            Assert.True(result.IsSuccess,result.Error?.Code);return result.Value;
        }
        public async Task<MutationReceipt> Fee(CreditCardInvoice invoice,decimal amount)
        {var result=await Handler.Handle(new AddCreditCardChargeCommand(Guid.NewGuid(),invoice.Id,invoice.Version,Unit.Card.Version,"Interest",amount,"BRL","Synthetic interest"),default);
         Assert.True(result.IsSuccess,result.Error?.Code);return result.Value;}
        public PayCreditCardInvoiceCommand Payment(CreditCardInvoice invoice,decimal amount,DateTimeOffset date)=>new(Guid.NewGuid(),invoice.Id,invoice.Version,
            Unit.Account.Id,Unit.Account.Version,amount,"BRL",date,"Synthetic payment");
    }
    private sealed record Factory(IFinanceUnit Unit):IFinanceUnitFactory
    {public Task<Result<IFinanceUnit>> BeginAsync(CancellationToken ct)=>Task.FromResult(Result<IFinanceUnit>.Success(Unit));}
    private sealed record Tenant(Guid? TenantId):ITenantContext {public bool IsResolved=>true;}
    private sealed class User:IUserContext
    {public bool IsAuthenticated=>true;public string Subject=>"synthetic";public IReadOnlySet<string> Permissions{get;}=new HashSet<string>{RassAppControleFin.Security.Permissions.AccountsWrite,RassAppControleFin.Security.Permissions.CreditCardsWrite,RassAppControleFin.Security.Permissions.CategoriesWrite};}
    public class CardUnit:ExpenseMutationTests.Unit
    {
        public CreditCard Card=null!;public Dictionary<Guid,CreditCardPurchase> Purchases{get;}=[];
        public Dictionary<Guid,CreditCardInvoice> Invoices{get;}=[];public List<CreditCardInstallment> Parts{get;}=[];
        public List<CreditCardAdjustment> Adjustments{get;}=[];public List<(string Kind,decimal Amount)> Movements{get;}=[];
        protected override object? Invoke(MethodInfo? method,object?[]? args)
        {
            var a=args!;switch(method!.Name)
            {
                case "CardAsync":return Task.FromResult<CreditCard?>((Guid)a[0]! == Card.Id?Card:null);
                case "CreditCardInvoiceAsync":return Task.FromResult(a.Length==3?Invoices.Values.SingleOrDefault(x=>x.CardId==(Guid)a[0]! && x.Competence==(DateOnly)a[1]!):Invoices.GetValueOrDefault((Guid)a[0]!));
                case "CreditCardPurchaseAsync":return Task.FromResult(Purchases.GetValueOrDefault((Guid)a[0]!));
                case "CreditCardInstallmentsAsync":return Task.FromResult<IReadOnlyList<CreditCardInstallment>>(Parts.Where(x=>x.PurchaseId==(Guid)a[0]!).OrderBy(x=>x.Number).ToArray());
                case "CreditCardPurchaseAdjustmentsAsync":return Task.FromResult<IReadOnlyList<CreditCardAdjustment>>(Adjustments.Where(x=>x.PurchaseId==(Guid)a[0]!).ToArray());
                case "CreditCardAdjustmentAsync":return Task.FromResult(Adjustments.SingleOrDefault(x=>x.Id==(Guid)a[0]!));
                case "CreditCardChargeCorrectionsAsync":return Task.FromResult<IReadOnlyList<CreditCardAdjustment>>(Adjustments.Where(x=>x.OriginalAdjustmentId==(Guid)a[0]!).ToArray());
                case "HasOpenCardInvoiceAsync":return Task.FromResult(Invoices.Values.Any(x=>x.TotalAmount>x.PaidAmount));
                case "CardMovement":Movements.Add(((string)a[5]!, (decimal)a[3]!));return null;
                case "Add":switch(a[0]){case CreditCardPurchase p:Purchases.Add(p.Id,p);return null;case CreditCardInvoice i:Invoices.Add(i.Id,i);return null;case CreditCardInstallment part:Parts.Add(part);return null;case CreditCardAdjustment adj:Adjustments.Add(adj);return null;}break;
            }
            return base.Invoke(method,args);
        }
    }
}
