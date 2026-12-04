using RassAppControleFin.Application.Features.Finance;
using RassAppControleFin.Security;
using RassAppControleFin.SharedKernel.Results;
using Xunit;
namespace RassAppControleFin.UnitTests;
public sealed class AccountStatementTests
{
    private static readonly Guid Id = Guid.Parse("a1111111-1111-4111-8111-111111111111");
    private static readonly DateTimeOffset Day = new(2026,11,1,0,0,0,TimeSpan.Zero);
    private static AccountView Account(decimal balance) => new(Id,"Fixture","BRL",balance,0,"Bank",null,null,true,1,false);
    private static AccountStatementQuery Query(int page=1,int size=30,string? kind=null,string? search=null)
        => new(Id,Day,Day.AddMonths(1),search,kind,page,size);
    private static TransactionView Tx(string flow,string status="Posted")
        => new(Guid.NewGuid(),Id,Guid.NewGuid(),999,"BRL",flow,status,Day.AddDays(-4),"Synthetic",1);
    private static StatementSource Row(decimal delta,string kind,int day,TransactionView? t=null,string description="Synthetic")
        => new(Guid.NewGuid(),t?.Id??Guid.NewGuid(),kind,delta,Day.AddDays(day),t?.OccurredAt,description,null,t);
    [Fact] public void Ledger_reconciles_opening_transfer_both_directions_and_card_payment()
    {
        var rows=new[]{Row(1000,"Opening",-1),Row(200,"Transaction",1,Tx("Income")),Row(-100,"Transaction",2,Tx("Expense")),
            Row(-50,"CardPayment",3),Row(-25,"Transfer",4),Row(15,"Transfer",5)};
        var s=AccountStatementProjection.Build(Account(1040),rows,[],Query());
        Assert.True(s.IsReconciled); Assert.Equal(1000,s.OpeningBalance); Assert.Equal(1040,s.ClosingBalance);
        Assert.Equal(200,s.Totals.Income); Assert.Equal(100,s.Totals.Expense);
        Assert.Equal(215,s.Totals.Inflows); Assert.Equal(175,s.Totals.Outflows); Assert.Equal(50,s.Totals.CardPayments);
    }
    [Fact] public void Adjustments_and_cancel_use_ledger_deltas_not_current_transaction_amount()
    {
        var t=Tx("Expense","Cancelled");
        var s=AccountStatementProjection.Build(Account(1000),[Row(1000,"Opening",-1),Row(-100,"Transaction",1,t),Row(-20,"Adjustment",2,t),Row(120,"Reversal",3,t)],[],Query());
        Assert.True(s.IsReconciled); Assert.Equal(0,s.Totals.Expense);
        Assert.Equal(new decimal[]{900,880,1000},s.History.Select(x=>x.Balance));
    }
    [Fact] public void Pagination_and_search_preserve_whole_period_totals_and_running_balance()
    {
        var rows=new[]{Row(100,"Opening",-1),Row(-10,"Transaction",1,Tx("Expense"),"first"),Row(20,"Transfer",2),Row(-5,"CardPayment",3)};
        var s=AccountStatementProjection.Build(Account(105),rows,[],Query(2,1));
        Assert.Equal(3,s.Entries.Total); Assert.Equal(110,Assert.Single(s.Entries.Items).BalanceAfter);
        Assert.Equal(105,s.ClosingBalance); Assert.Equal(10,s.Totals.Expense);
        var f=AccountStatementProjection.Build(Account(105),rows,[],Query(search:"FIRST"));
        Assert.Single(f.Entries.Items); Assert.Equal(90,f.Entries.Items[0].BalanceAfter);
        Assert.Equal(105,f.ClosingBalance); Assert.Equal(3,f.History.Count); Assert.Equal(10,f.FilteredOutflows);
    }
    [Fact] public void Booking_time_drives_balance_and_operation_time_is_not_invented()
    {
        var t=Tx("Expense");
        var s=AccountStatementProjection.Build(Account(75),[Row(100,"Opening",0),Row(-25,"Transaction",2,t)],[],Query());
        Assert.Equal(0,s.OpeningBalance); Assert.Equal(100,s.Totals.OpeningEntries);
        Assert.Equal(t.OccurredAt,Assert.Single(s.Entries.Items,x=>x.Kind=="Transaction").OperationAt);
        Assert.Null(Assert.Single(s.Entries.Items,x=>x.Kind=="Opening").OperationAt);
    }
    [Fact] public void Pending_foreign_accounts_and_currencies_never_enter_realized_totals()
    {
        var t=Tx("Expense","Pending");
        var s=AccountStatementProjection.Build(Account(100),[Row(100,"Opening",-1)],
          [t with{OccurredAt=Day.AddDays(2)},t with{AccountId=Guid.NewGuid()},t with{Currency="USD"},t with{OccurredAt=Day.AddMonths(2)}],Query(kind:"Pending"));
        Assert.Empty(s.Entries.Items); Assert.Single(s.Pending); Assert.Equal(100,s.ClosingBalance); Assert.Equal(0,s.Totals.Expense);
    }
    [Fact] public void Divergence_is_visible_and_does_not_generate_adjustments()
    {
        var s=AccountStatementProjection.Build(Account(101),[Row(100,"Opening",-1)],[],Query());
        Assert.False(s.IsReconciled); Assert.Equal(100,s.LedgerBalance); Assert.Equal(101,s.Account.Balance);
    }
    [Fact] public void Half_open_period_excludes_end_booking_from_history_but_reconciles_current_balance()
    {
        var s=AccountStatementProjection.Build(Account(120),[Row(100,"Opening",-1),Row(20,"Transfer",30)],[],new(Id,Day,Day.AddDays(30)));
        Assert.Equal(100,s.ClosingBalance); Assert.Equal(120,s.LedgerBalance); Assert.Empty(s.Entries.Items);
    }
    [Theory][InlineData("accounts")][InlineData("transactions")]
    public async Task Missing_permission_never_queries_store(string missing)
    {
        var store=new Store(); var s=await new AccountStatementHandler(store,new User(missing)).Handle(Query(),default);
        Assert.False(s.IsSuccess); Assert.Equal(0,store.Calls);
    }
    [Theory][InlineData("Bogus",0)][InlineData("Transfer",0)][InlineData("Transfer",1)][InlineData("Income",1)][InlineData("Expense",1)]
    public void Query_validates_filters_and_page(string kind,int page)
        => Assert.Equal(kind is "Transfer" or "Income" or "Expense" && page==1,new AccountStatementValidator().Validate(Query(page:page,kind:kind)).IsValid);
    [Fact]
    public void Expense_filter_retains_linked_adjustments_and_pending_without_including_card_payment()
    {
        var t=Tx("Expense");
        var s=AccountStatementProjection.Build(Account(85),[Row(100,"Opening",-1),Row(-10,"Transaction",1,t),Row(-5,"CardPayment",2)],
            [t with{Status="Pending",OccurredAt=Day.AddDays(3)}],Query(kind:"Expense"));
        Assert.Single(s.Entries.Items);Assert.Single(s.Pending);Assert.Equal(10,s.FilteredOutflows);
        Assert.Equal(15,s.Totals.Outflows);Assert.Equal(85,s.ClosingBalance);
    }    private sealed class User(string missing):IUserContext
    {
        public bool IsAuthenticated=>true; public string Subject=>"synthetic";
        public IReadOnlySet<string> Permissions=>new HashSet<string>{missing=="accounts"?RassAppControleFin.Security.Permissions.TransactionsRead:RassAppControleFin.Security.Permissions.AccountsRead};
    }
    private sealed class Store:IAccountStatementReadStore
    {
        public int Calls{get;private set;}
        public Task<Result<AccountStatementView?>> StatementAsync(AccountStatementQuery q,CancellationToken ct)
        {Calls++;return Task.FromResult(Result<AccountStatementView?>.SuccessOptional(null));}
    }
}
