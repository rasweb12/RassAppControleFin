using FluentValidation;
using RassAppControleFin.Domain.ValueObjects;
namespace RassAppControleFin.Application.Features.Finance;
public sealed class UpdateCreditCardPurchaseValidator : MutationValidator<UpdateCreditCardPurchaseCommand>
{
    public UpdateCreditCardPurchaseValidator()
    {RuleFor(x=>x.Id).NotEmpty();RuleFor(x=>x.Version).GreaterThan(0);RuleFor(x=>x.CardVersion).GreaterThan(0);
     RuleFor(x=>x.CategoryId).NotEmpty();RuleFor(x=>x.Description).NotEmpty().MaximumLength(500);
     RuleFor(x=>x.Reason).NotEmpty().MaximumLength(500);RuleFor(x=>x).Must(x=>Money.IsValid(x.Amount,x.Currency));
     RuleFor(x=>x.OccurredAt).Must(x=>x.Offset==TimeSpan.Zero);
     RuleFor(x=>x.AdjustmentInvoiceVersion).GreaterThan(0).When(x=>x.AdjustmentInvoiceId.HasValue);}
}
public sealed class CancelCreditCardPurchaseValidator : MutationValidator<CancelCreditCardPurchaseCommand>
{
    public CancelCreditCardPurchaseValidator()
    {RuleFor(x=>x.Id).NotEmpty();RuleFor(x=>x.Version).GreaterThan(0);RuleFor(x=>x.CardVersion).GreaterThan(0);
     RuleFor(x=>x.Reason).NotEmpty().MaximumLength(500);
     RuleFor(x=>x.AdjustmentInvoiceVersion).GreaterThan(0).When(x=>x.AdjustmentInvoiceId.HasValue);}
}
public sealed class AddCreditCardChargeValidator : MutationValidator<AddCreditCardChargeCommand>
{
    public AddCreditCardChargeValidator()
    {RuleFor(x=>x.InvoiceId).NotEmpty();RuleFor(x=>x.InvoiceVersion).GreaterThan(0);RuleFor(x=>x.CardVersion).GreaterThan(0);
     RuleFor(x=>x.Kind).Must(x=>x is "Interest" or "Fee");RuleFor(x=>x).Must(x=>Money.IsValid(x.Amount,x.Currency));
     RuleFor(x=>x.Reason).NotEmpty().MaximumLength(500);}
}
public sealed class CorrectCreditCardChargeValidator : MutationValidator<CorrectCreditCardChargeCommand>
{
    public CorrectCreditCardChargeValidator()
    {RuleFor(x=>x.Id).NotEmpty();RuleFor(x=>x.InvoiceVersion).GreaterThan(0);RuleFor(x=>x.CardVersion).GreaterThan(0);
     RuleFor(x=>x.CorrectedAmount).InclusiveBetween(0,99999999999999.99m).Must(x=>decimal.Round(x,2)==x);
     RuleFor(x=>x.Reason).NotEmpty().MaximumLength(500);
     RuleFor(x=>x.AdjustmentInvoiceVersion).GreaterThan(0).When(x=>x.AdjustmentInvoiceId.HasValue);}
}