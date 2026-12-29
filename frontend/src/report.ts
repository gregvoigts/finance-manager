/** The amounts of one line of the report. */
export interface Row {
  /** One amount for each month from January to December. */
  months: number[]
  total: number
}

/** A top-level category, including its subcategories. Its amounts are negative for expenses. */
export interface CategoryRow extends Row {
  id: number
  name: string
  /** The stored name of its icon, to be shown with `CategoryIcon`. */
  icon: string
  /** A subcategory without an id, a name and an icon holds the transactions assigned to the parent itself. */
  subcategories: (Row & { id: number | null; name: string | null; icon: string | null })[]
}

/** The monthly report of one year. */
export interface Report {
  /** The years with transactions, newest first. */
  years: number[]
  year: number | null
  income: Row
  /** Positive, unlike the expenses of a category. */
  expenses: Row
  net: Row
  categories: CategoryRow[]
  uncategorizedIncome: Row | null
  uncategorizedExpenses: Row | null
}

/**
 * Names all months in German.
 *
 * @param format - Whether to abbreviate the names.
 * @returns Twelve names from January to December.
 */
export const monthNames = (format: 'short' | 'long') =>
  Array.from({ length: 12 }, (_, month) =>
    new Date(Date.UTC(2000, month)).toLocaleDateString('de-DE', { month: format, timeZone: 'UTC' }),
  )

/**
 * Tells whether a month has any income or expenses.
 *
 * @param report - The report of the month's year.
 * @param month - The month from 0 to 11.
 * @returns True if at least one of them is not zero.
 */
export const hasFigures = (report: Report, month: number) =>
  report.income.months[month] !== 0 || report.expenses.months[month] !== 0
