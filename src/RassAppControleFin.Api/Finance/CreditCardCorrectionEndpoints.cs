using MediatR;
using RassAppControleFin.Application.Features.Finance;
using RassAppControleFin.Contracts;
using RassAppControleFin.Security;
namespace RassAppControleFin.Api.Finance;
public static partial class FinanceEndpoints
{
    private static void MapCardCorrections(RouteGroupBuilder finance)
    {
        finance.MapGet("/credit-cards/{id:guid}/purchases",(Guid id,int? page,int? pageSize,ISender s,HttpContext h,CancellationToken ct)
            =>Query(s,new ListCreditCardPurchasesQuery(id,page??1,pageSize??50),h,ct)).RequireAuthorization(Permissions.CreditCardsRead);
        finance.MapGet("/credit-cards/{id:guid}/adjustments",(Guid id,int? page,int? pageSize,ISender s,HttpContext h,CancellationToken ct)
            =>Query(s,new ListCreditCardAdjustmentsQuery(id,page??1,pageSize??50),h,ct)).RequireAuthorization(Permissions.CreditCardsRead);
        finance.MapPut("/credit-card-purchases/{id:guid}",(Guid id,UpdateCreditCardPurchaseRequest r,ISender s,HttpContext h,CancellationToken ct)
            =>Send(s,new UpdateCreditCardPurchaseCommand(r.OperationId,id,r.Version,r.CardVersion,r.CategoryId,r.Amount,r.Currency,
                r.OccurredAt,r.Description,r.Reason,r.AdjustmentInvoiceId,r.AdjustmentInvoiceVersion),h,ct)).RequireAuthorization(Permissions.CreditCardsWrite);
        // POST retains an operation id/body for audit and safe retries; no physical deletion is exposed.
        finance.MapPost("/credit-card-purchases/{id:guid}/cancel",(Guid id,CancelCreditCardPurchaseRequest r,ISender s,HttpContext h,CancellationToken ct)
            =>Send(s,new CancelCreditCardPurchaseCommand(r.OperationId,id,r.Version,r.CardVersion,r.Reason,r.AdjustmentInvoiceId,r.AdjustmentInvoiceVersion),h,ct))
            .RequireAuthorization(Permissions.CreditCardsWrite);
        finance.MapPost("/credit-card-invoices/{id:guid}/charges",(Guid id,AddCreditCardChargeRequest r,ISender s,HttpContext h,CancellationToken ct)
            =>Send(s,new AddCreditCardChargeCommand(r.OperationId,id,r.InvoiceVersion,r.CardVersion,r.Kind,r.Amount,r.Currency,r.Reason),h,ct))
            .RequireAuthorization(Permissions.CreditCardsWrite);
        finance.MapPost("/credit-card-adjustments/{id:guid}/corrections",(Guid id,CorrectCreditCardChargeRequest r,ISender s,HttpContext h,CancellationToken ct)
            =>Send(s,new CorrectCreditCardChargeCommand(r.OperationId,id,r.InvoiceVersion,r.CardVersion,r.CorrectedAmount,r.Reason,
                r.AdjustmentInvoiceId,r.AdjustmentInvoiceVersion),h,ct)).RequireAuthorization(Permissions.CreditCardsWrite);
    }
}