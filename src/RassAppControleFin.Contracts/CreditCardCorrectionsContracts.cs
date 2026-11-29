namespace RassAppControleFin.Contracts;
public sealed record UpdateCreditCardPurchaseRequest(Guid OperationId,long Version,long CardVersion,Guid CategoryId,
    decimal Amount,string Currency,DateTimeOffset OccurredAt,string Description,string Reason,Guid? AdjustmentInvoiceId=null,long? AdjustmentInvoiceVersion=null);
public sealed record CancelCreditCardPurchaseRequest(Guid OperationId,long Version,long CardVersion,string Reason,
    Guid? AdjustmentInvoiceId=null,long? AdjustmentInvoiceVersion=null);
public sealed record AddCreditCardChargeRequest(Guid OperationId,long InvoiceVersion,long CardVersion,string Kind,decimal Amount,string Currency,string Reason);
public sealed record CorrectCreditCardChargeRequest(Guid OperationId,long InvoiceVersion,long CardVersion,decimal CorrectedAmount,string Reason,
    Guid? AdjustmentInvoiceId=null,long? AdjustmentInvoiceVersion=null);