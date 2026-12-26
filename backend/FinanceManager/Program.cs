using FinanceManager.Data;
using FinanceManager.Health;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Database")));

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.UseStaticFiles();

var api = app.MapGroup("/api");
api.MapHealth();
api.MapFallback("{**path}", () => Results.NotFound());

app.MapFallbackToFile("index.html");

app.Run();
