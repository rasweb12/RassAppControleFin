using Microsoft.EntityFrameworkCore;
using RassAppControleFin.Application.Features.Finance;
using RassAppControleFin.Domain.Entities.Finance;
using RassAppControleFin.SharedKernel.Results;
namespace RassAppControleFin.Infrastructure.Persistence;
public sealed partial class FinanceReadStore : ICreditCardDetailStore
{
    public Task<Result<Page<CreditCardPurchaseView>>> PurchasesAsync(ListCreditCardPurchasesQuery q,CancellationToken ct)=>Read(async()=>
    {
        var source=db.CreditCardPurchases.AsNoTracking().Where(x=>x.CardId==q.CardId);
        var purchases=await source.OrderByDescending(x=>x.PurchasedOn).ThenBy(x=>x.Id)
            .Skip((q.Page-1)*q.PageSize).Take(q.PageSize).ToListAsync(ct);
        var ids=purchases.Select(x=>x.Id).ToArray();
        var installments=await db.CreditCardInstallments.AsNoTracking().Where(x=>ids.Contains(x.PurchaseId)).OrderBy(x=>x.Number).ToListAsync(ct);
        return new Page<CreditCardPurchaseView>(purchases.Select(x=>new CreditCardPurchaseView(x.Id,x.CardId,x.CategoryId,x.Description,
            x.Amount,x.Currency,x.PurchasedOn,x.InstallmentCount,x.IsCancelled,x.Version,
            installments.Where(i=>i.PurchaseId==x.Id).Select(i=>new CreditCardInstallmentView(i.Id,i.InvoiceId,i.Number,i.Amount,i.Competence,i.Status)).ToArray())).ToArray(),
            await source.CountAsync(ct),q.Page,q.PageSize);
    },ct);
    public Task<Result<Page<CreditCardAdjustmentView>>> AdjustmentsAsync(ListCreditCardAdjustmentsQuery q,CancellationToken ct)=>Read(()=>PageAsync(
        db.Set<CreditCardAdjustment>().AsNoTracking().Where(x=>x.CardId==q.CardId).OrderByDescending(x=>x.CreatedAt).ThenBy(x=>x.Id)
        .Select(x=>new CreditCardAdjustmentView(x.Id,x.CardId,x.InvoiceId,x.SourceInvoiceId,x.PurchaseId,x.OriginalAdjustmentId,
            x.Kind,x.Amount,x.Currency,x.Reason,x.CreatedAt,x.Version)),q.Page,q.PageSize,ct),ct);
}