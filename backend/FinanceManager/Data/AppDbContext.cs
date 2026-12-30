using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FinanceManager.Data;

/// <summary>The app's database.</summary>
/// <param name="options">How to connect to the database.</param>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    /// <summary>The users of the app.</summary>
    public DbSet<User> Users => Set<User>();
    /// <summary>The bank accounts of all users.</summary>
    public DbSet<Account> Accounts => Set<Account>();
    /// <summary>The IBANs of all accounts.</summary>
    public DbSet<AccountIban> AccountIbans => Set<AccountIban>();
    /// <summary>The balances reported for the accounts, by date.</summary>
    public DbSet<ReportedBalance> ReportedBalances => Set<ReportedBalance>();
    /// <summary>The movements, which are seen through their sides.</summary>
    public DbSet<Movement> Movements => Set<Movement>();
    /// <summary>The sides of the movements, one for each account that sees one.</summary>
    public DbSet<MovementSide> MovementSides => Set<MovementSide>();

    /// <summary>The categories of all users.</summary>
    public DbSet<Category> Categories => Set<Category>();

    /// <summary>The LLM settings of the users, one row for each user who has set them.</summary>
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
