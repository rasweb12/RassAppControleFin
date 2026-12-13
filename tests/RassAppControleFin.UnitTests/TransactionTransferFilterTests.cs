using RassAppControleFin.Application.Features.Finance;
using Xunit;
namespace RassAppControleFin.UnitTests;
public sealed class TransactionTransferFilterTests
{
    [Fact]
    public void Transfer_filter_supported_by_read_store_must_be_accepted_by_validator()
    {
        var result = new ListTransactionsValidator().Validate(new ListTransactionsQuery(Flow: "Transfer"));
        Assert.True(result.IsValid, string.Join(";", result.Errors.Select(x => x.ErrorMessage)));
    }
}