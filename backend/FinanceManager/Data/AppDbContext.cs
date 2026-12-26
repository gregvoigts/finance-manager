using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FinanceManager.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<ReportedBalance> ReportedBalances => Set<ReportedBalance>();
    public DbSet<Movement> Movements => Set<Movement>();
    public DbSet<MovementSide> MovementSides => Set<MovementSide>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<AiSettings> AiSettings => Set<AiSettings>();

    /// <summary>The session signing keys, kept here so that sessions survive replacing the app container.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>
    /// Begins a transaction that waits for the user's other ones begun here, so that these run one at a time: imports,
    /// merges, creating and deleting accounts, reporting balances, and all changes to categories and categorizations.
    /// </summary>
    public async Task<IDbContextTransaction> BeginExclusiveAsync(int userId, CancellationToken cancellationToken)
    {
        var transaction = await Database.BeginTransactionAsync(cancellationToken);
        await Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM "Users" WHERE "Id" = {userId} FOR NO KEY UPDATE""", cancellationToken);
        return transaction;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasIndex(user => user.Name).IsUnique();

        modelBuilder.Entity<AiSettings>().HasKey(settings => settings.UserId);
        modelBuilder.Entity<AiSettings>().HasOne<User>().WithOne().HasForeignKey<AiSettings>(settings => settings.UserId);

        modelBuilder.Entity<Category>().HasOne<User>().WithMany().HasForeignKey(category => category.UserId);

        modelBuilder.Entity<Account>(account =>
        {
            account.HasOne<User>().WithMany().HasForeignKey(a => a.UserId);
            // Accounts without an IBAN do not conflict, because Postgres treats nulls as distinct.
            account.HasIndex(a => new { a.UserId, a.Iban }).IsUnique();
        });
    }
}
