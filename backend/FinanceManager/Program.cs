using FinanceManager.Accounts;
using FinanceManager.Ai;
using FinanceManager.Auth;
using FinanceManager.Categories;
using FinanceManager.Data;
using FinanceManager.Import;
using FinanceManager.Reports;
using FinanceManager.Transactions;
using Microsoft.EntityFrameworkCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Database")));
builder.Services.AddSessions();
builder.Services.AddAi();

WebApplication app = builder.Build();

await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
{
    AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (args is ["reset-password"])
    {
        return await PasswordReset.RunAsync(db);
    }

    await db.Database.MigrateAsync();
}

// Before authorization, because the login page needs its files.
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

RouteGroupBuilder api = app.MapGroup("/api");
api.MapAuth();
api.MapAiSettings();
api.MapAiCategorization();
api.MapAccounts();
api.MapCategories();
api.MapImport();
api.MapTransactions();
api.MapMonthlyReport();
api.MapFallback("{**path}", () => Results.NotFound());

app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();
return 0;
