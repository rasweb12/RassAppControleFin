using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RassAppControleFin.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RassAppControleFin.Application.Features.Finance;
using RassAppControleFin.Infrastructure.Configuration;
using RassAppControleFin.Infrastructure.Persistence;
using RassAppControleFin.Infrastructure.Persistence.Seed;
using RassAppControleFin.MultiTenancy;
using RassAppControleFin.Security;
using RassAppControleFin.SharedKernel.Results;
using Xunit;
namespace RassAppControleFin.IntegrationTests.Database;

[Collection(PostgresCollection.Name)]
public sealed class AccountStatementReadTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Statement_reconciles_actual_ledger_payments_reversal_transfer_pages_and_rls()
    {
        await using var db=fixture.CreateContext();
        var user=new User(DevelopmentSeed.Alice); var tenant=new Tenant(DevelopmentSeed.TenantA);
        var factory=new FinanceUnitFactory(db,new TenantTransactionFactory(db,tenant,user,Options.Create(new DatabaseOptions())),tenant,user);
        var handler=new FinanceMutationHandlers(factory,user,tenant);
        var store=new FinanceReadStore(db,factory,NullLogger<FinanceReadStore>.Instance);
        async Task<MutationReceipt> Run(IFinanceMutation command)
        {var result=await MediatRSend(command);Assert.True(result.IsSuccess,result.Error?.Code);return result.Value;}
        Task<Result<MutationReceipt>> MediatRSend(IFinanceMutation command)=>command switch
        {
            OpenAccountCommand c=>handler.Handle(c,default), CreateCategoryCommand c=>handler.Handle(c,default),
            CreateTransactionCommand c=>handler.Handle(c,default), CancelTransactionCommand c=>handler.Handle(c,default),
            TransferCommand c=>handler.Handle(c,default), CreateCardCommand c=>handler.Handle(c,default),
            CreateCreditCardPurchaseCommand c=>handler.Handle(c,default),PayCreditCardInvoiceCommand c=>handler.Handle(c,default),
            _=>throw new InvalidOperationException()
        };
        var a=await Run(new OpenAccountCommand(Guid.NewGuid(),"S21 "+Guid.NewGuid(),"BRL",1000));
        var b=await Run(new OpenAccountCommand(Guid.NewGuid(),"S21 "+Guid.NewGuid(),"BRL",200));
        var category=await Run(new CreateCategoryCommand(Guid.NewGuid(),"S21 "+Guid.NewGuid(),"Expense"));
        var expense=await Run(new CreateTransactionCommand(Guid.NewGuid(),a.ResourceId,category.ResourceId,100,"BRL","Expense","Posted",DateTimeOffset.UtcNow,"S21 expense",a.Version));
        var transfer=await Run(new TransferCommand(Guid.NewGuid(),a.ResourceId,b.ResourceId,50,"BRL",DateTimeOffset.UtcNow,"S21 transfer",expense.SourceVersion!.Value,b.Version));
        var reversal=await Run(new CancelTransactionCommand(Guid.NewGuid(),expense.ResourceId,expense.Version,transfer.SourceVersion!.Value));
        var card=await Run(new CreateCardCommand(Guid.NewGuid(),"S21 "+Guid.NewGuid(),"BRL",200,2,9,"Synthetic",null,a.ResourceId,null));
        await Run(new CreateCreditCardPurchaseCommand(Guid.NewGuid(),card.ResourceId,card.Version,category.ResourceId,50,"BRL",DateTimeOffset.UtcNow,"S21 purchase",1));
        var invoices=await store.CreditCardInvoicesAsync(new(card.ResourceId),default);
        Assert.True(invoices.IsSuccess);
        var invoice=Assert.Single(invoices.Value.Items);
        var payment=new PayCreditCardInvoiceCommand(Guid.NewGuid(),invoice.Id,invoice.Version,a.ResourceId,
            reversal.SourceVersion!.Value,50,"BRL",DateTimeOffset.UtcNow,"S21 invoice payment");
        var receipt=await Run(payment); Assert.Equal(receipt,await Run(payment));
        await Run(new CreateTransactionCommand(Guid.NewGuid(),a.ResourceId,category.ResourceId,30,"BRL","Expense","Pending",DateTimeOffset.UtcNow.AddDays(4),"S21 future",receipt.SourceVersion!.Value));
        var from=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);var to=from.AddYears(100);
        var q=new AccountStatementQuery(a.ResourceId,from,to,PageSize:2);
        var result=await store.StatementAsync(q,default);Assert.True(result.IsSuccess,result.Error?.Code);var s=result.Value!;
        Assert.True(s.IsReconciled);Assert.Equal(900,s.Account.Balance);Assert.Equal(900,s.LedgerBalance);
        Assert.Equal(0,s.Totals.Expense);Assert.Equal(50,s.Totals.CardPayments);
        Assert.Equal(5,s.Entries.Total);Assert.Equal(2,s.Entries.Items.Count);Assert.Single(s.Pending);
        var second=await store.StatementAsync(q with{Page=2},default);
        Assert.Equal(s.Totals,second.Value!.Totals);Assert.Equal(s.ClosingBalance,second.Value.ClosingBalance);
        var incoming=await store.StatementAsync(q with{AccountId=b.ResourceId},default);
        Assert.Equal(250,incoming.Value!.LedgerBalance);Assert.Equal(0,incoming.Value.Totals.Income);Assert.Equal(50,incoming.Value.Totals.Inflows);
        var payments=await store.StatementAsync(q with{Kind="CardPayment"},default);
        Assert.Equal("S21 invoice payment",Assert.Single(payments.Value!.Entries.Items).Description);
        foreach(var (subject,tenantId) in new[]{(DevelopmentSeed.Bob,DevelopmentSeed.TenantA),(DevelopmentSeed.Carol,DevelopmentSeed.TenantB)})
        {
            await using var foreignDb=fixture.CreateContext();var foreignUser=new User(subject);var foreignTenant=new Tenant(tenantId);
            var foreignFactory=new FinanceUnitFactory(foreignDb,new TenantTransactionFactory(foreignDb,foreignTenant,foreignUser,Options.Create(new DatabaseOptions())),foreignTenant,foreignUser);
            var foreign=await new FinanceReadStore(foreignDb,foreignFactory,NullLogger<FinanceReadStore>.Instance).StatementAsync(q,default);
            Assert.True(foreign.IsSuccess,foreign.Error?.Code);Assert.Null(foreign.Value);
        }
    }
    [Fact]
    public async Task Statement_preserves_booking_history_income_expense_adjustments_and_whole_filter_totals()
    {
        await using var db = fixture.CreateContext();
        var user = new User(DevelopmentSeed.Alice); var tenant = new Tenant(DevelopmentSeed.TenantA);
        var factory = new FinanceUnitFactory(db, new TenantTransactionFactory(db, tenant, user, Options.Create(new DatabaseOptions())), tenant, user);
        var commands = new FinanceMutationHandlers(factory, user, tenant);
        var store = new FinanceReadStore(db, factory, NullLogger<FinanceReadStore>.Instance);
        var account = (await commands.Handle(new OpenAccountCommand(Guid.NewGuid(), "S21 history " + Guid.NewGuid(), "BRL", 1000), default)).Value;
        var incomeCategory = (await commands.Handle(new CreateCategoryCommand(Guid.NewGuid(), "S21 income " + Guid.NewGuid(), "Income"), default)).Value;
        var expenseCategory = (await commands.Handle(new CreateCategoryCommand(Guid.NewGuid(), "S21 expense " + Guid.NewGuid(), "Expense"), default)).Value;
        var operationDate = new DateTimeOffset(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);
        var incomeResult = await commands.Handle(new CreateTransactionCommand(Guid.NewGuid(), account.ResourceId, incomeCategory.ResourceId, 300, "BRL", "Income", "Posted", operationDate, "S21 salary", account.Version), default);
        Assert.True(incomeResult.IsSuccess, incomeResult.Error?.Code); var income = incomeResult.Value;
        var expenseResult = await commands.Handle(new CreateTransactionCommand(Guid.NewGuid(), account.ResourceId, expenseCategory.ResourceId, 100, "BRL", "Expense", "Posted", operationDate.AddDays(1), "S21 groceries", income.SourceVersion!.Value), default);
        Assert.True(expenseResult.IsSuccess, expenseResult.Error?.Code); var expense = expenseResult.Value;
        var allQuery = new AccountStatementQuery(account.ResourceId, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1), PageSize: 1);
        var beforeEdit = (await store.StatementAsync(allQuery, default)).Value!;
        Assert.Equal(1200, beforeEdit.Account.Balance); Assert.True(beforeEdit.IsReconciled);
        var edited = await commands.Handle(new EditTransactionCommand(Guid.NewGuid(), expense.ResourceId, expense.Version, expenseCategory.ResourceId, 80, "BRL", "Posted", operationDate.AddDays(1), "S21 groceries corrected", expense.SourceVersion!.Value), default);
        Assert.True(edited.IsSuccess, edited.Error?.Code);
        var statement = (await new AccountStatementHandler(store, user).Handle(allQuery, default)).Value;
        Assert.Equal(1220, statement.Account.Balance); Assert.Equal(1220, statement.LedgerBalance); Assert.True(statement.IsReconciled);
        Assert.Equal(300, statement.Totals.Income); Assert.Equal(80, statement.Totals.Expense);
        Assert.Equal(1000, statement.Totals.OpeningEntries); Assert.Equal(4, statement.Entries.Total);
        Assert.Single(statement.Entries.Items); Assert.Equal(4, statement.History.Count);
        Assert.Equal(1220, statement.History[^1].Balance);
        var incomeOnly = (await store.StatementAsync(allQuery with { Kind = "Income", Search = "salary" }, default)).Value!;
        Assert.Equal(300, incomeOnly.FilteredInflows); Assert.Equal(1, incomeOnly.Entries.Total);
        var expenseOnly = (await store.StatementAsync(allQuery with { Kind = "Expense", Search = "groceries" }, default)).Value!;
        Assert.Equal(2, expenseOnly.Entries.Total); Assert.Single(expenseOnly.Entries.Items);
        Assert.Equal(100, expenseOnly.FilteredOutflows); Assert.Equal(20, expenseOnly.FilteredInflows);
        var adjustment = (await store.StatementAsync(allQuery with { Kind = "Adjustment" }, default)).Value!;
        var adjustmentEntry = Assert.Single(adjustment.Entries.Items); Assert.Equal(20, adjustmentEntry.Delta);
        Assert.Equal(operationDate.AddDays(1), adjustmentEntry.OperationAt);
        Assert.True(adjustmentEntry.BookedAt > operationDate.AddDays(1));
        var historical = (await store.StatementAsync(allQuery with { From = operationDate, To = operationDate.AddMonths(1) }, default)).Value!;
        Assert.Empty(historical.History); Assert.Equal(0, historical.ClosingBalance);
        var after = (await store.StatementAsync(allQuery with { From = DateTimeOffset.UtcNow.AddMinutes(1), To = DateTimeOffset.UtcNow.AddDays(1) }, default)).Value!;
        Assert.Equal(1220, after.OpeningBalance); Assert.Equal(1220, after.ClosingBalance); Assert.Empty(after.Entries.Items);
        // Only authentication is simulated in this in-process test host. The endpoint,
        // membership resolution, permissions, handler, RLS and PostgreSQL reads are real.
        await using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = fixture.RuntimeConnection,
                ["Database:RuntimeRole"] = "rass_app_runtime_v2",
                ["PlatformAdministration:ConnectionString"] = "",
                ["Neon:AuthBaseUrl"] = "", ["Neon:JwksUrl"] = "",
                ["Neon:ExpectedIssuer"] = "", ["Neon:ExpectedAudience"] = "",
                ["Gemini:Enabled"] = "false"
            })).ConfigureServices(services => services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "Sprint21Fixture";
                options.DefaultChallengeScheme = "Sprint21Fixture";
            }).AddScheme<AuthenticationSchemeOptions, StatementFixtureAuthentication>("Sprint21Fixture", _ => { })));
        using var client = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Tenant-ID", DevelopmentSeed.TenantA.ToString());
        client.DefaultRequestHeaders.Add("X-S21-Subject", DevelopmentSeed.Alice);
        var path = $"/api/v1/accounts/{account.ResourceId}/statement?from={Uri.EscapeDataString(allQuery.From.ToString("O"))}&to={Uri.EscapeDataString(allQuery.To.ToString("O"))}&pageSize=1";
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<AccountStatementDto>>();
        Assert.True(body!.Success); Assert.Equal(1220, body.Data!.Account.Balance);
        Assert.Equal(body.Data.Account.Balance, body.Data.LedgerBalance); Assert.True(body.Data.IsReconciled);
        Assert.Equal(300, body.Data.Totals.Income); Assert.Equal(80, body.Data.Totals.Expense);
        client.DefaultRequestHeaders.Remove("X-S21-Subject"); client.DefaultRequestHeaders.Add("X-S21-Subject", DevelopmentSeed.Bob);
        using var hidden = await client.GetAsync(path); Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        client.DefaultRequestHeaders.Remove("X-Tenant-ID"); client.DefaultRequestHeaders.Add("X-Tenant-ID", DevelopmentSeed.TenantB.ToString());
        using var denied = await client.GetAsync(path); Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }
    private sealed record Tenant(Guid? TenantId):ITenantContext {public bool IsResolved=>true;}
    private sealed class User(string subject):IUserContext
    {
        public bool IsAuthenticated=>true;public string Subject=>subject;
        public IReadOnlySet<string> Permissions=>PermissionCatalog.ForRole("TenantAdmin");
    }
}

// Never registered by the application: fixture headers are understood only by this test host.
public sealed class StatementFixtureAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var subject = Request.Headers["X-S21-Subject"].ToString();
        if (subject != DevelopmentSeed.Alice && subject != DevelopmentSeed.Bob)
            return Task.FromResult(AuthenticateResult.NoResult());
        var identity = new ClaimsIdentity([new Claim("sub", subject)], Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}