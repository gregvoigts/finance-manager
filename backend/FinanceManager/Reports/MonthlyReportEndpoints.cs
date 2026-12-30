using System.Security.Claims;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Reports;

/// <summary>The endpoint for the income and expenses of a year.</summary>
public static class MonthlyReportEndpoints
{
    /// <summary>One amount for each month from January to December.</summary>
    /// <param name="Months">Twelve amounts in euros from January to December.</param>
    private record Row(decimal[] Months)
    {
        /// <summary>The sum of the months.</summary>
        public decimal Total => Months.Sum();
    }

    /// <summary>The amounts of a subcategory, or of the transactions assigned to the parent itself.</summary>
    /// <param name="Id">The subcategory's id, or null for the parent itself.</param>
    /// <param name="Name">The subcategory's name, or null for the parent itself.</param>
    /// <param name="Icon">The name of the subcategory's icon, or null for the parent itself.</param>
    /// <param name="Months">Twelve amounts in euros from January to December, negative for expenses.</param>
    private record SubcategoryRow(int? Id, string? Name, string? Icon, decimal[] Months) : Row(Months);

    /// <summary>The amounts of a top-level category, including its subcategories.</summary>
    /// <param name="Id">The category's id.</param>
    /// <param name="Name">The category's name.</param>
    /// <param name="Icon">The name of the category's icon.</param>
    /// <param name="Months">Twelve amounts in euros from January to December, negative for expenses.</param>
    /// <param name="Subcategories">
    /// The subcategories with transactions, whose rows add up to this one. Empty if all are assigned to the
    /// category itself.
    /// </param>
    private record CategoryRow(
        int Id, string Name, string Icon, decimal[] Months, SubcategoryRow[] Subcategories) : Row(Months);

    /// <summary>Adds the endpoint for the report.</summary>
    /// <param name="api">The routes that require a login.</param>
    public static void MapMonthlyReport(this IEndpointRouteBuilder api) => api.MapGet("/monthly-report", GetAsync);

    /// <summary>
    /// Returns the months of a year, by default the newest one with transactions. Transfers never count.
    /// A top-level category and its subcategories are netted per month: a surplus is income, a deficit an expense.
    /// Uncategorized transactions have nothing in common, so each counts by its own sign. Net is therefore always the
    /// sum of all transactions. Category amounts are negative for expenses.
    /// </summary>
    /// <param name="user">The logged-in user, whose transactions count.</param>
    /// <param name="db">The database.</param>
    /// <param name="hiddenAccountId">The ids of the accounts to leave out. Empty counts all accounts.</param>
    /// <param name="cancellationToken">Cancels the queries when the client disconnects.</param>
    /// <param name="year">The calendar year, or null for the newest one with transactions.</param>
    /// <returns>The report, without rows if the year has no transactions.</returns>
    private static async Task<object> GetAsync(
        ClaimsPrincipal user,
        AppDbContext db,
        int[] hiddenAccountId,
        CancellationToken cancellationToken,
        int? year = null)
    {
        int userId = user.GetId();
        IQueryable<MovementSide> transactions = db.MovementSides
            .Where(side => side.Account.UserId == userId && side.Movement.Sides.Count == 1);
        // Includes hidden accounts, so that hiding one does not change the year.
        List<int> years = await transactions
            .Select(side => side.BookingDate.Year).Distinct().OrderDescending().ToListAsync(cancellationToken);
        year ??= years.Select(value => (int?)value).FirstOrDefault();

        var sums = await transactions
            .Where(side => side.BookingDate.Year == year && !hiddenAccountId.Contains(side.AccountId))
            .GroupBy(side => new { side.Movement.CategoryId, side.BookingDate.Month, Incoming = side.Amount > 0 })
            .Select(group => new
            {
                group.Key.CategoryId, group.Key.Month, group.Key.Incoming, Amount = group.Sum(side => side.Amount),
            })
            .ToListAsync(cancellationToken);
        var categories = await db.Categories
            .Where(category => category.UserId == userId)
            .Select(category => new { category.Id, category.Name, category.Icon, category.ParentId })
            .ToListAsync(cancellationToken);

        ILookup<int?, (int Month, decimal Amount)> amounts = sums
            .Where(sum => sum.CategoryId != null)
            .ToLookup(sum => sum.CategoryId, sum => (sum.Month, sum.Amount));
        ILookup<bool, (int Month, decimal Amount)> uncategorized = sums
            .Where(sum => sum.CategoryId == null)
            .ToLookup(sum => sum.Incoming, sum => (sum.Month, sum.Amount));

        var rows = new List<CategoryRow>();
        foreach (var category in categories.Where(category => category.ParentId == null))
        {
            List<SubcategoryRow> subcategories = categories
                .Where(child => child.ParentId == category.Id && amounts.Contains(child.Id))
                .Select(child => new SubcategoryRow(child.Id, child.Name, child.Icon, ByMonth(amounts[child.Id])))
                .ToList();
            decimal[] own = ByMonth(amounts[category.Id]);
            bool hasOwn = amounts.Contains(category.Id);
            if (!hasOwn && subcategories.Count == 0)
            {
                continue;
            }

            decimal[] months = Add([own, .. subcategories.Select(row => row.Months)]);
            if (hasOwn && subcategories.Count > 0)
            {
                subcategories.Add(new SubcategoryRow(null, null, null, own));
            }

            rows.Add(new CategoryRow(category.Id, category.Name, category.Icon, months, [.. subcategories]));
        }

        decimal[] uncategorizedIncome = ByMonth(uncategorized[true]);
        decimal[] uncategorizedExpenses = ByMonth(uncategorized[false]);
        decimal[] income = Add(
            [uncategorizedIncome, .. rows.Select(row => row.Months.Select(amount => Math.Max(amount, 0)))]);
        decimal[] net = Add([uncategorizedIncome, uncategorizedExpenses, .. rows.Select(row => row.Months)]);

        return new
        {
            Years = years,
            Year = year,
            Income = new Row(income),
            Expenses = new Row([.. income.Zip(net, (incoming, total) => incoming - total)]),
            Net = new Row(net),
            Categories = rows,
            // Null if there are no such transactions.
            UncategorizedIncome = uncategorized.Contains(true) ? new Row(uncategorizedIncome) : null,
            UncategorizedExpenses = uncategorized.Contains(false) ? new Row(uncategorizedExpenses) : null,
        };
    }

    /// <summary>Adds up the amounts of each month.</summary>
    /// <param name="amounts">Pairs of a month from 1 to 12 and an amount in euros.</param>
    /// <returns>Twelve sums from January to December, zero for a month without amounts.</returns>
    private static decimal[] ByMonth(IEnumerable<(int Month, decimal Amount)> amounts)
    {
        decimal[] months = new decimal[12];
        foreach ((int month, decimal amount) in amounts)
        {
            months[month - 1] += amount;
        }

        return months;
    }

    /// <summary>Adds up several rows month by month.</summary>
    /// <param name="rows">Rows of twelve amounts in euros from January to December.</param>
    /// <returns>Twelve sums from January to December.</returns>
    private static decimal[] Add(IEnumerable<IEnumerable<decimal>> rows) =>
        ByMonth(rows.SelectMany(row => row.Select((amount, index) => (index + 1, amount))));
}
