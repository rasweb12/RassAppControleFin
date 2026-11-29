using MediatR;
using RassAppControleFin.Security;
using RassAppControleFin.SharedKernel.Results;
namespace RassAppControleFin.Application.Features.Finance;

public sealed record UpdateCreditCardPurchaseCommand(Guid OperationId,Guid Id,long Version,long CardVersion,
    Guid CategoryId,decimal Amount,string Currency,DateTimeOffset OccurredAt,string Description,string Reason,
    Guid? AdjustmentInvoiceId=null,long? AdjustmentInvoiceVersion=null) : IFinanceMutation
{ public string Permission=>Permissions.CreditCardsWrite; }
public sealed record CancelCreditCardPurchaseCommand(Guid OperationId,Guid Id,long Version,long CardVersion,string Reason,
    Guid? AdjustmentInvoiceId=null,long? AdjustmentInvoiceVersion=null) : IFinanceMutation
{ public string Permission=>Permissions.CreditCardsWrite; }
public sealed record AddCreditCardChargeCommand(Guid OperationId,Guid InvoiceId,long InvoiceVersion,long CardVersion,
    string Kind,decimal Amount,string Currency,string Reason) : IFinanceMutation
{ public string Permission=>Permissions.CreditCardsWrite; }
public sealed record CorrectCreditCardChargeCommand(Guid OperationId,Guid Id,long InvoiceVersion,long CardVersion,
    decimal CorrectedAmount,string Reason,Guid? AdjustmentInvoiceId=null,long? AdjustmentInvoiceVersion=null) : IFinanceMutation
{ public string Permission=>Permissions.CreditCardsWrite; }
public sealed record CreditCardInstallmentView(Guid Id,Guid InvoiceId,int Number,decimal Amount,DateOnly Competence,string Status);
public sealed record CreditCardPurchaseView(Guid Id,Guid CardId,Guid CategoryId,string Description,decimal Amount,string Currency,
    DateOnly PurchasedOn,int InstallmentCount,bool IsCancelled,long Version,IReadOnlyList<CreditCardInstallmentView> Installments);
public sealed record CreditCardAdjustmentView(Guid Id,Guid CardId,Guid InvoiceId,Guid? SourceInvoiceId,Guid? PurchaseId,
    Guid? OriginalAdjustmentId,string Kind,decimal Amount,string Currency,string Reason,DateTimeOffset CreatedAt,long Version);
public sealed record ListCreditCardPurchasesQuery(Guid CardId,int Page=1,int PageSize=50) : IRequest<Result<Page<CreditCardPurchaseView>>>,IPageQuery;
public sealed record ListCreditCardAdjustmentsQuery(Guid CardId,int Page=1,int PageSize=50) : IRequest<Result<Page<CreditCardAdjustmentView>>>,IPageQuery;
public interface ICreditCardDetailStore
{
    Task<Result<Page<CreditCardPurchaseView>>> PurchasesAsync(ListCreditCardPurchasesQuery query,CancellationToken ct);
    Task<Result<Page<CreditCardAdjustmentView>>> AdjustmentsAsync(ListCreditCardAdjustmentsQuery query,CancellationToken ct);
}
public sealed class CreditCardDetailHandlers(ICreditCardDetailStore store) :
    IRequestHandler<ListCreditCardPurchasesQuery,Result<Page<CreditCardPurchaseView>>>,
    IRequestHandler<ListCreditCardAdjustmentsQuery,Result<Page<CreditCardAdjustmentView>>>
{
    public Task<Result<Page<CreditCardPurchaseView>>> Handle(ListCreditCardPurchasesQuery q,CancellationToken ct)=>store.PurchasesAsync(q,ct);
    public Task<Result<Page<CreditCardAdjustmentView>>> Handle(ListCreditCardAdjustmentsQuery q,CancellationToken ct)=>store.AdjustmentsAsync(q,ct);
}