using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<ReportedBalance> ReportedBalances => Set<ReportedBalance>();
    public DbSet<Movement> Movements => Set<Movement>();
    public DbSet<MovementSide> MovementSides => Set<MovementSide>();

    public DbSet<AiSettings> AiSettings => Set<AiSettings>();

    /// <summary>The session signing keys, kept here so that sessions survive replacing the app container.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasIndex(user => user.Name).IsUnique();

        modelBuilder.Entity<AiSettings>().HasKey(settings => settings.UserId);
        modelBuilder.Entity<AiSettings>().HasOne<User>().WithOne().HasForeignKey<AiSettings>(settings => settings.UserId);

        modelBuilder.Entity<Account>(account =>
        {
            account.HasOne<User>().WithMany().HasForeignKey(a => a.UserId);
            // Accounts without an IBAN do not conflict, because Postgres treats nulls as distinct.
            account.HasIndex(a => new { a.UserId, a.Iban }).IsUnique();
        });
    }
}
