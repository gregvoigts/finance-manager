# 02: Filter by income, expenses and transfers

Status: resolved
Blocked by: 01

Spec: [spec.md](../spec.md), sections: Income and expense, Transaction list endpoint, Filters in the list

## What to build

The user can limit the list to Einnahmen, Ausgaben or Umbuchungen with a new filter "Typ". Income and expenses mean exactly what the monthly report counts.

## Acceptance criteria

- [x] "Typ" is a clearable single choice and is kept in the address
- [x] A categorized transaction counts by the monthly sum of its top-level category including subcategories, an uncategorized one by its own sign; a sum or amount of zero is an expense
- [x] The sum covers the whole calendar month, pending transactions and only the selected accounts; no other filter influences it, including a date range shorter than a month
- [x] A refund in a category with a deficit is listed under expenses
- [x] The endpoint refuses an unknown type
- [x] API tests show that the listed income and expenses add up to the report's figures by month and by year, including with a hidden account
