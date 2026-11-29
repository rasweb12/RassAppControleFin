using System.Text.Json;
using MediatR;
using RassAppControleFin.Application.Abstractions.Persistence;
using RassAppControleFin.Domain.Entities.Finance;
using RassAppControleFin.Domain.ValueObjects;
using RassAppControleFin.SharedKernel.Results;
namespace RassAppControleFin.Application.Features.Finance;

public sealed partial class FinanceMutationHandlers :
    IRequestHandler<UpdateCreditCardPurchaseCommand,Result<MutationReceipt>>,
    IRequestHandler<CancelCreditCardPurchaseCommand,Result<MutationReceipt>>,
    IRequestHandler<AddCreditCardChargeCommand,Result<MutationReceipt>>,
    IRequestHandler<CorrectCreditCardChargeCommand,Result<MutationReceipt>>
{
    public Task<Result<MutationReceipt>> Handle(AddCreditCardChargeCommand c,CancellationToken ct)=>Execute(c,async unit=>
    {
        var invoice=await unit.CreditCardInvoiceAsync(c.InvoiceId,ct);
        if(invoice is null) return Missing();
        var card=await unit.CardAsync(invoice.CardId,ct);
        if(card is null) return Missing();
        if(invoice.Version!=c.InvoiceVersion || card.Version!=c.CardVersion) return Conflict();
        if(card.IsArchived || c.Currency!=invoice.Currency || c.Currency!=card.Currency || c.Kind is not ("Interest" or "Fee")
            || !Money.IsValid(c.Amount,c.Currency)) return Fail("INVOICE_CHARGE_INVALID","Juros ou encargo invalido.");
        if(!await unit.InvoiceAccountingMatchesAsync(invoice.Id,invoice.TotalAmount-invoice.ChargesAmount,ct))
            return Fail("CARD_RECONCILIATION_REQUIRED","Fatura e parcelas divergentes; classifique o historico antes de adicionar encargos.");
        if(!invoice.TryAdjustCharges(c.Amount))
            return Fail("PAID_INVOICE_PROTECTED","A fatura paga e preservada. Registre o ajuste em uma fatura nao paga.");
        card.RecordInvoiceChange();
        var entry=CreditCardAdjustment.Record(TenantId,Subject,card.Id,invoice.Id,c.Kind,c.Amount,c.Currency,c.Reason,
            JsonSerializer.Serialize(new {c.Amount,c.Kind,Allocation="Charges"}));
        unit.Add(entry);
        return Result<MutationReceipt>.Success(new(entry.Id,c.OperationId,invoice.Version,card.Version));
    },ct);

    public Task<Result<MutationReceipt>> Handle(CorrectCreditCardChargeCommand c,CancellationToken ct)=>Execute(c,async unit=>
    {
        var original=await unit.CreditCardAdjustmentAsync(c.Id,ct);
        if(original is null) return Missing();
        if(original.Kind is not ("Interest" or "Fee") || original.OriginalAdjustmentId is not null)
            return Fail("CHARGE_CORRECTION_INVALID","Selecione o lancamento original de juros ou encargos.");
        var source=await unit.CreditCardInvoiceAsync(original.InvoiceId,ct);
        var card=await unit.CardAsync(original.CardId,ct);
        if(source is null || card is null) return Missing();
        if(source.Version!=c.InvoiceVersion || card.Version!=c.CardVersion) return Conflict();
        if(card.IsArchived || source.CardId!=card.Id || c.CorrectedAmount<0 || decimal.Round(c.CorrectedAmount,2)!=c.CorrectedAmount)
            return Fail("CHARGE_CORRECTION_INVALID","Correcao de encargo invalida.");
        if(!await unit.InvoiceAccountingMatchesAsync(source.Id,source.TotalAmount-source.ChargesAmount,ct))
            return Fail("CARD_RECONCILIATION_REQUIRED","Fatura e parcelas divergentes; concilie o historico.");
        var corrections=await unit.CreditCardChargeCorrectionsAsync(original.Id,ct);
        var prior=original.Amount+corrections.Sum(x=>x.Amount);
        var delta=c.CorrectedAmount-prior;
        var target=source;
        var principalCredit=false;
        if(source.PaidAmount>0 && delta!=0)
        {
            if(c.AdjustmentInvoiceId is null || c.AdjustmentInvoiceVersion is null)
                return Fail("ADJUSTMENT_INVOICE_REQUIRED","Selecione uma fatura nao paga para preservar o historico.");
            target=await unit.CreditCardInvoiceAsync(c.AdjustmentInvoiceId.Value,ct);
            if(target is null) return Missing();
            if(target.Version!=c.AdjustmentInvoiceVersion) return Conflict();
            if(target.Id==source.Id || target.CardId!=card.Id || target.PaidAmount!=0 || target.Currency!=card.Currency)
                return Fail("ADJUSTMENT_INVOICE_INVALID","A fatura de ajuste deve ser do mesmo cartao e nao pode ter pagamentos.");
            principalCredit=delta<0;
        }
        if(!await unit.InvoiceAccountingMatchesAsync(target.Id,target.TotalAmount-target.ChargesAmount,ct))
            return Fail("CARD_RECONCILIATION_REQUIRED","Fatura de ajuste divergente; concilie o historico.");
        if(delta!=0 && !(principalCredit ? target.TryAdjustPrincipal(delta) : target.TryAdjustCharges(delta)))
            return Fail("ADJUSTMENT_EXCEEDS_OPEN_AMOUNT","O ajuste exige saldo devedor suficiente na fatura nao paga.");
        if(principalCredit && !card.TryPay(Money.Create(-delta,card.Currency)))
            return Fail("CARD_PAYMENT_INVALID","Divida principal divergente; concilie o cartao.");
        if(!principalCredit) card.RecordInvoiceChange();
        var entry=CreditCardAdjustment.Record(TenantId,Subject,card.Id,target.Id,"ChargeCorrection",delta,card.Currency,c.Reason,
            JsonSerializer.Serialize(new {PreviousAmount=prior,c.CorrectedAmount,Allocation=principalCredit?"Principal":"Charges"}),
            sourceInvoiceId:source.Id,originalAdjustmentId:original.Id);
        unit.Add(entry);
        return Result<MutationReceipt>.Success(new(entry.Id,c.OperationId,target.Version,card.Version));
    },ct);

    public Task<Result<MutationReceipt>> Handle(UpdateCreditCardPurchaseCommand c,CancellationToken ct)=>Execute(c,unit=>
        RevisePurchaseAsync(unit,c.OperationId,c.Id,c.Version,c.CardVersion,c.CategoryId,c.Amount,c.Currency,
            DateOnly.FromDateTime(c.OccurredAt.UtcDateTime),c.Description,c.Reason,false,c.AdjustmentInvoiceId,c.AdjustmentInvoiceVersion,ct),ct);
    public Task<Result<MutationReceipt>> Handle(CancelCreditCardPurchaseCommand c,CancellationToken ct)=>Execute(c,unit=>
        RevisePurchaseAsync(unit,c.OperationId,c.Id,c.Version,c.CardVersion,null,0,null,null,null,c.Reason,true,
            c.AdjustmentInvoiceId,c.AdjustmentInvoiceVersion,ct),ct);

    private async Task<Result<MutationReceipt>> RevisePurchaseAsync(IFinanceUnit unit,Guid operationId,Guid id,long version,
        long cardVersion,Guid? categoryId,decimal amount,string? currency,DateOnly? day,string? description,string reason,
        bool cancel,Guid? adjustmentInvoiceId,long? adjustmentInvoiceVersion,CancellationToken ct)
    {
        var purchase=await unit.CreditCardPurchaseAsync(id,ct);
        if(purchase is null) return Missing();
        var card=await unit.CardAsync(purchase.CardId,ct);
        if(card is null) return Missing();
        if(purchase.Version!=version || card.Version!=cardVersion) return Conflict();
        if(card.IsArchived || purchase.IsCancelled) return Fail("PURCHASE_INACTIVE","Compra ou cartao inativo.");
        if(!cancel)
        {
            var category=await unit.CategoryAsync(categoryId!.Value,ct);
            if(!ValidCategory(category,FinancialFlow.Expense) || currency!=card.Currency || !Money.IsValid(amount,currency!))
                return Fail("CARD_PURCHASE_INVALID","Categoria, moeda ou valor invalido.");
        }
        var parts=await unit.CreditCardInstallmentsAsync(purchase.Id,ct);
        var previousAdjustments=await unit.CreditCardPurchaseAdjustmentsAsync(purchase.Id,ct);
        var historical=previousAdjustments.Where(x=>x.SourceInvoiceId is not null && x.SourceInvoiceId!=x.InvoiceId
            && x.Kind is ("PurchaseEdit" or "PurchaseCancel")).ToArray();
        if(parts.Count!=purchase.InstallmentCount || parts.Any(x=>x.Status=="Cancelled")
            || parts.Sum(x=>x.Amount)+historical.Sum(x=>x.Amount)!=purchase.Amount)
            return Fail("CARD_RECONCILIATION_REQUIRED","Compra e parcelas divergentes; concilie os registros antes de corrigir.");
        var before=new {purchase.CategoryId,purchase.Description,purchase.Amount,purchase.PurchasedOn,purchase.Version,
            Installments=parts.Select(x=>new{x.Id,x.InvoiceId,x.Number,x.Amount,x.Competence,x.Status}).ToArray()};
        var financial=cancel || amount!=purchase.Amount || day!=purchase.PurchasedOn;
        var values=cancel?Enumerable.Repeat(0m,parts.Count).ToArray():CreditCardPurchase.SplitAmount(amount,parts.Count).ToArray();
        if(!cancel && values.Any(x=>x<=0)) return Fail("INSTALLMENT_AMOUNT_INVALID","Cada parcela deve ter pelo menos um centavo.");
        var changes=new Dictionary<Guid,(CreditCardInvoice Invoice,decimal Delta)>();
        var revised=new List<(CreditCardInstallment Part,CreditCardInvoice Invoice,decimal Amount)>();
        var historicalDeltas=new List<(Guid Target,Guid Source,decimal Delta)>();
        CreditCardInvoice? adjustment=null;
        foreach(var part in parts)
        {
            var source=await unit.CreditCardInvoiceAsync(part.InvoiceId,ct);
            if(source is null || source.CardId!=card.Id) return Missing();
            if(!financial) continue;
            if(!await unit.InvoiceAccountingMatchesAsync(source.Id,source.TotalAmount-source.ChargesAmount,ct))
                return Fail("CARD_RECONCILIATION_REQUIRED","Fatura e parcelas divergentes; concilie o historico.");
            if(source.PaidAmount>0)
            {
                var effectiveAmount=part.Amount+historical.Where(x=>x.SourceInvoiceId==source.Id).Sum(x=>x.Amount);
                var delta=values[part.Number-1]-effectiveAmount;
                if(delta==0) continue;
                if(adjustment is null)
                {
                    if(adjustmentInvoiceId is null || adjustmentInvoiceVersion is null)
                        return Fail("ADJUSTMENT_INVOICE_REQUIRED","Selecione uma fatura nao paga para preservar parcelas ja pagas.");
                    adjustment=await unit.CreditCardInvoiceAsync(adjustmentInvoiceId.Value,ct);
                    if(adjustment is null) return Missing();
                    if(adjustment.Version!=adjustmentInvoiceVersion) return Conflict();
                    if(adjustment.CardId!=card.Id || adjustment.Currency!=card.Currency || adjustment.PaidAmount!=0)
                        return Fail("ADJUSTMENT_INVOICE_INVALID","A fatura de ajuste deve ser do mesmo cartao e nao pode ter pagamentos.");
                }
                if(!await unit.InvoiceAccountingMatchesAsync(adjustment.Id,adjustment.TotalAmount-adjustment.ChargesAmount,ct))
                    return Fail("CARD_RECONCILIATION_REQUIRED","Fatura de ajuste divergente; concilie o historico.");
                AddDelta(adjustment,delta);historicalDeltas.Add((adjustment.Id,source.Id,delta));
            }
            else
            {
                AddDelta(source,-part.Amount);
                if(!cancel)
                {
                    var target=await InvoiceForAsync(unit,card,day!.Value.AddMonths(part.Number-1),ct);
                    if(!await unit.InvoiceAccountingMatchesAsync(target.Id,target.TotalAmount-target.ChargesAmount,ct))
                        return Fail("CARD_RECONCILIATION_REQUIRED","Fatura de destino divergente; concilie o historico.");
                    if(target.PaidAmount!=0) return Fail("PAID_INVOICE_PROTECTED","A nova data aponta para uma fatura com pagamentos.");
                    AddDelta(target,values[part.Number-1]);revised.Add((part,target,values[part.Number-1]));
                }
            }
        }
        foreach(var change in changes.Values)
            if(!change.Invoice.TryAdjustPrincipal(change.Delta))
                return Fail("ADJUSTMENT_EXCEEDS_OPEN_AMOUNT","O credito exige saldo principal suficiente na fatura nao paga.");
        var debtDelta=(cancel?0m:amount)-purchase.Amount;
        if(debtDelta>0 && !card.TryCharge(Money.Create(debtDelta,card.Currency)))
            return Fail("CARD_LIMIT_EXCEEDED","A correcao de compra excede o limite disponivel.");
        if(debtDelta<0 && !card.TryPay(Money.Create(-debtDelta,card.Currency)))
            return Fail("CARD_RECONCILIATION_REQUIRED","Divida principal divergente; nao foi efetuado estorno bancario.");
        if(debtDelta==0) card.RecordInvoiceChange();
        foreach(var item in revised) item.Part.Revise(item.Invoice.Id,item.Amount,item.Invoice.Competence);
        if(cancel)
        {
            foreach(var part in parts)
            {
                var source=await unit.CreditCardInvoiceAsync(part.InvoiceId,ct);
                if(source!.PaidAmount==0) part.Cancel();
            }
            purchase.Cancel();
        }
        else purchase.Revise(categoryId!.Value,description!,Money.Create(amount,currency!),day!.Value);
        var snapshot=JsonSerializer.Serialize(new {Before=before,After=new{purchase.CategoryId,purchase.Description,purchase.Amount,
            purchase.PurchasedOn,purchase.Version,purchase.IsCancelled,
            Installments=parts.Select(x=>new{x.Id,x.InvoiceId,x.Number,x.Amount,x.Competence,x.Status}).ToArray()}});
        if(changes.Count==0)
        {
            unit.Add(CreditCardAdjustment.Record(TenantId,Subject,card.Id,parts[0].InvoiceId,cancel?"PurchaseCancel":"PurchaseEdit",
                0,card.Currency,reason,snapshot,purchase.Id));
        }
        foreach(var change in changes.Values)
        {
            var preserved=historicalDeltas.Where(x=>x.Target==change.Invoice.Id).ToArray();
            var directDelta=change.Delta-preserved.Sum(x=>x.Delta);
            if(directDelta!=0 || preserved.Length==0)
                unit.Add(CreditCardAdjustment.Record(TenantId,Subject,card.Id,change.Invoice.Id,cancel?"PurchaseCancel":"PurchaseEdit",
                    directDelta,card.Currency,reason,snapshot,purchase.Id));
            foreach(var adjustmentDelta in preserved)
                unit.Add(CreditCardAdjustment.Record(TenantId,Subject,card.Id,adjustmentDelta.Target,cancel?"PurchaseCancel":"PurchaseEdit",
                    adjustmentDelta.Delta,card.Currency,reason,snapshot,purchase.Id,adjustmentDelta.Source));
        }
        return Result<MutationReceipt>.Success(new(purchase.Id,operationId,purchase.Version,card.Version));

        void AddDelta(CreditCardInvoice invoice,decimal delta)
        {
            var existing=changes.GetValueOrDefault(invoice.Id);
            changes[invoice.Id]=(invoice,existing.Delta+delta);
        }
    }
}
