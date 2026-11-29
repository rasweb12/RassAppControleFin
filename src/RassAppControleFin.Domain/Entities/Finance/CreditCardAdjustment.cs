namespace RassAppControleFin.Domain.Entities.Finance;

// Append-only monetary/metadata correction. Original payments and paid installments remain unchanged.
public sealed class CreditCardAdjustment : FinancialAggregate
{
    private CreditCardAdjustment(Guid id, Guid tenantId, string userId, DateTimeOffset createdAt) : base(id,tenantId,userId,createdAt) { }
    public Guid CardId { get; private set; }
    public Guid InvoiceId { get; private set; }
    public Guid? SourceInvoiceId { get; private set; }
    public Guid? PurchaseId { get; private set; }
    public Guid? OriginalAdjustmentId { get; private set; }
    public string Kind { get; private set; } = "";
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "";
    public string Reason { get; private set; } = "";
    public string SnapshotJson { get; private set; } = "{}";
    public static CreditCardAdjustment Record(Guid tenantId,string subject,Guid cardId,Guid invoiceId,
        string kind,decimal amount,string currency,string reason,string snapshotJson,Guid? purchaseId=null,
        Guid? sourceInvoiceId=null,Guid? originalAdjustmentId=null)
    {
        if(cardId==Guid.Empty || invoiceId==Guid.Empty || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length>500
            || kind is not ("Interest" or "Fee" or "PurchaseEdit" or "PurchaseCancel" or "ChargeCorrection")
            || decimal.Round(amount,2)!=amount || Math.Abs(amount)>99999999999999.99m)
            throw new ArgumentException("Invalid card adjustment.");
        return new(Guid.NewGuid(),tenantId,subject,DateTimeOffset.UtcNow)
        {CardId=cardId,InvoiceId=invoiceId,Kind=kind,Amount=amount,Currency=currency,Reason=reason.Trim(),
         SnapshotJson=snapshotJson,PurchaseId=purchaseId,SourceInvoiceId=sourceInvoiceId,OriginalAdjustmentId=originalAdjustmentId};
    }
}