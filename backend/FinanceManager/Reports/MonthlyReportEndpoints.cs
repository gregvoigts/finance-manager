using System.Security.Claims;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceManager.Reports;

public static class MonthlyReportEndpoints
{
    /// <summary>One amount for each month from January to December.</summary>
    private record Row(decimal[] Months)
    {
        public decimal Total => Months.Sum();
    }

    /// <summary>Without a name, the transactions assigned to the parent itself.</summary>
    private record SubcategoryRow(string? Name, decimal[] Months) : Row(Months);

    /// <summary>Includes the subcategories, whose rows add up to this one.</summary>
    private record CategoryRow(string Name, decimal[] Months, SubcategoryRow[] Subcategories) : Row(Months);

    public static void MapMonthlyReport(this IEndpointRouteBuilder api) => api.MapGet("/monthly-report", GetAsync);

    /// <summary>
    /// Returns the months of a year, by default the newest one with transactions. Transfers never count.
    /// A top-level category and its subcategories are netted per month: a surplus is income, a deficit an expense.
    /// Uncategorized transactions have nothing in common, so each counts by its own sign. Net is therefore always the
    /// sum of all transactions. Category amounts are negative for expenses.
    /// </summary>
    private static async Task<object> GetAsync(
        ClaimsPrincipal user, AppDbContext db, int[] hiddenAccountId, CancellationToken cancellationToken, int? year = null)
    {
        var userId = user.GetId();
        var transactions = db.MovementSides.Where(side => side.Account.UserId == userId && side.Movement.Sides.Count == 1);
        // Includes hidden accounts, so that hiding one does not change the year.
        var years = await transactions
            .Select(side => side.BookingDate.Year).Distinct().OrderDescending().ToListAsync(cancellationToken);
        year ??= years.Select(value => (int?)value).FirstOrDefault();

        var sums = await transactions
            .Where(side => side.BookingDate.Year == year && !hiddenAccountId.Contains(side.AccountId))
            .GroupBy(side => new { side.Movement.CategoryId, side.BookingDate.Month, Incoming = side.Amount > 0 })
            .Select(group => new { group.Key.CategoryId, group.Key.Month, group.Key.Incoming, Amount = group.Sum(side => side.Amount) })
            .ToListAsync(cancellationToken);
        var categories = await db.Categories
            .Where(category => category.UserId == userId)
            .Select(category => new { category.Id, category.Name, category.ParentId })
            .ToListAsync(cancellationToken);

        var amounts = sums.Where(sum => sum.CategoryId != null).ToLookup(sum => sum.CategoryId, sum => (sum.Month, sum.Amount));
        var uncategorized = sums.Where(sum => sum.CategoryId == null).ToLookup(sum => sum.Incoming, sum => (sum.Month, sum.Amount));

        var rows = new List<CategoryRow>();
        foreach (var category in categories.Where(category => category.ParentId == null))
        {
            var subcategories = categories
                .Where(child => child.ParentId == category.Id && amounts.Contains(child.Id))
                .Select(child => new SubcategoryRow(child.Name, ByMonth(amounts[child.Id])))
                .ToList();
            var own = ByMonth(amounts[category.Id]);
            var hasOwn = amounts.Contains(category.Id);
            if (!hasOwn && subcategories.Count == 0)
            {
                continue;
            }

            var months = Add([own, .. subcategories.Select(row => row.Months)]);
            if (hasOwn && subcategories.Count > 0)
            {
                subcategories.Add(new SubcategoryRow(null, own));
            }

            rows.Add(new CategoryRow(category.Name, months, [.. subcategories]));
        }

        var uncategorizedIncome = ByMonth(uncategorized[true]);
        var uncategorizedExpenses = ByMonth(uncategorized[false]);
        var income = Add([uncategorizedIncome, .. rows.Select(row => row.Months.Select(amount => Math.Max(amount, 0)))]);
        var net = Add([uncategorizedIncome, uncategorizedExpenses, .. rows.Select(row => row.Months)]);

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

    private static decimal[] ByMonth(IEnumerable<(int Month, decimal Amount)> amounts)
    {
        var months = new decimal[12];
        foreach (var (month, amount) in amounts)
        {
            months[month - 1] += amount;
        }

        return months;
    }

    private static decimal[] Add(IEnumerable<IEnumerable<decimal>> rows) =>
        ByMonth(rows.SelectMany(row => row.Select((amount, index) => (index + 1, amount))));
}
