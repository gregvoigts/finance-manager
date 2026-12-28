using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FinanceManager.Data;

/// <summary>The app's database.</summary>
/// <param name="options">How to connect to the database.</param>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<AccountIban> AccountIbans => Set<AccountIban>();
    public DbSet<ReportedBalance> ReportedBalances => Set<ReportedBalance>();
    public DbSet<Movement> Movements => Set<Movement>();
    public DbSet<MovementSide> MovementSides => Set<MovementSide>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<AiSettings> AiSettings => Set<AiSettings>();

    /// <summary>The session signing keys, kept here so that sessions survive replacing the app container.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>
    /// Begins a transaction that waits for the user's other ones begun here, so that these run one at a time: imports,
    /// merges, creating and deleting accounts, adding and removing IBANs, reporting balances, and all changes to
    /// categories and categorizations.
    /// </summary>
    /// <param name="userId">The user whose data the transaction reads or changes.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>The transaction, which is undone if it is disposed before it is committed.</returns>
    public async Task<IDbContextTransaction> BeginExclusiveAsync(int userId, CancellationToken cancellationToken)
    {
        IDbContextTransaction transaction = await Database.BeginTransactionAsync(cancellationToken);
        await Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM "Users" WHERE "Id" = {userId} FOR NO KEY UPDATE""", cancellationToken);
        return transaction;
    }

    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasIndex(user => user.Name).IsUnique();

        modelBuilder.Entity<AiSettings>().HasKey(settings => settings.UserId);
        modelBuilder.Entity<AiSettings>().HasOne<User>().WithOne()
            .HasForeignKey<AiSettings>(settings => settings.UserId);

        modelBuilder.Entity<Category>().HasOne<User>().WithMany().HasForeignKey(category => category.UserId);

        modelBuilder.Entity<Account>().HasOne<User>().WithMany().HasForeignKey(account => account.UserId);
        // The key includes the user, so that an IBAN cannot have another user than its account.
        modelBuilder.Entity<Account>().HasMany(account => account.Ibans).WithOne()
            .HasForeignKey(iban => new { iban.AccountId, iban.UserId })
            .HasPrincipalKey(account => new { account.Id, account.UserId });
    }
}
