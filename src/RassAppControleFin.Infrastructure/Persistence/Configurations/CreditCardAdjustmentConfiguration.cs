using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RassAppControleFin.Domain.Entities;
using RassAppControleFin.Domain.Entities.Finance;
namespace RassAppControleFin.Infrastructure.Persistence.Configurations;
internal sealed class CreditCardAdjustmentConfiguration : IEntityTypeConfiguration<CreditCardAdjustment>
{
    public void Configure(EntityTypeBuilder<CreditCardAdjustment> b)
    {
        b.HasBaseType((Type?)null); b.ToTable("CreditCardAdjustments");
        b.HasKey(x=>new{x.TenantId,x.UserId,x.Id});b.Property(x=>x.Id).ValueGeneratedNever();
        b.Property(x=>x.UserId).HasMaxLength(256);b.Property(x=>x.Version).IsConcurrencyToken();b.Ignore(x=>x.DomainEvents);
        b.Property(x=>x.Amount).HasPrecision(16,2);b.Property(x=>x.Currency).HasMaxLength(3);
        b.Property(x=>x.Kind).HasMaxLength(24);b.Property(x=>x.Reason).HasMaxLength(500);
        b.Property(x=>x.SnapshotJson).HasColumnType("jsonb");
        b.HasOne<Tenant>().WithMany().HasForeignKey(x=>x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CreditCard>().WithMany().HasForeignKey(x=>new{x.TenantId,x.UserId,x.CardId}).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CreditCardInvoice>().WithMany().HasForeignKey(x=>new{x.TenantId,x.UserId,x.InvoiceId}).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CreditCardInvoice>().WithMany().HasForeignKey(x=>new{x.TenantId,x.UserId,x.SourceInvoiceId}).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CreditCardPurchase>().WithMany().HasForeignKey(x=>new{x.TenantId,x.UserId,x.PurchaseId}).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CreditCardAdjustment>().WithMany().HasForeignKey(x=>new{x.TenantId,x.UserId,x.OriginalAdjustmentId}).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x=>new{x.TenantId,x.UserId,x.CardId,x.CreatedAt,x.Id});
        b.HasIndex(x=>new{x.TenantId,x.UserId,x.OriginalAdjustmentId});
        b.ToTable("CreditCardAdjustments",t=>{
            t.HasCheckConstraint("CK_CreditCardAdjustments_Kind","\"Kind\" IN ('Interest','Fee','PurchaseEdit','PurchaseCancel','ChargeCorrection')");
            t.HasCheckConstraint("CK_CreditCardAdjustments_Currency","\"Currency\" IN ('BRL','USD','EUR')");
            t.HasCheckConstraint("CK_CreditCardAdjustments_Scope","length(btrim(\"UserId\")) BETWEEN 1 AND 256 AND \"Version\" > 0 AND length(btrim(\"Reason\")) > 0");
        });
    }
}