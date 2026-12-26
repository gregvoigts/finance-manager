using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);
