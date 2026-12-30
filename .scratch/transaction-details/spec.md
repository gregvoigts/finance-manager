# Transaction details, sorting and the jump from the monthly report

Status: ready-for-agent

Terms follow [GLOSSARY.md](../../GLOSSARY.md). Extends the [initial version](../finance-manager/spec.md). The design is in `docs/Design/Finance Manager UI-project`: "Umsätze", "Umsatz im Detail", "Umbuchung im Detail" and "Umbuchung, ein Auszug fehlt". Where this spec and the design differ, this spec wins; the differences are listed under Further Notes.

## Problem Statement

The user sees only part of what the bank reported about a transaction. The value date, the counterparty's IBAN and the original statement row are stored but shown nowhere, and a transfer does not show the data of its two accounts.

The transaction list is always sorted by date, so the user cannot find the largest expenses or group entries by counterparty. It can be filtered by category, but not by income, expense or transfer.

The monthly report shows figures without showing what they consist of. To check one, the user has to rebuild its filters by hand, and for income and expenses this is impossible, because the report nets refunds within their category.

## Solution

Clicking an entry in the list opens a panel beside it with everything known about the transaction or transfer. The user can step through the filtered list from there.

The list can be sorted by any column with data. A new filter "Typ" selects income, expenses or transfers, and the account filter accepts several accounts.

Clicking an amount in the monthly report opens the list with exactly the transactions that make up that amount. The browser's Back button returns to the same report.

## User Stories

### Details

1. As the user, I want to click an entry in the list, so that I see all its details without leaving the list.
2. As the user, I want to open an entry with the keyboard and close the panel with Escape, so that I do not need a mouse.
3. As the user, I want the focus to move into the panel and back to the entry when I close it, so that I keep my place.
4. As the user, I want controls inside a row to keep working without opening the panel, so that I can still select entries and assign categories.
5. As the user, I want the open entry highlighted in the list, so that I see which one the panel belongs to.
6. As the user, I want the list to become compact while the panel is open, so that both fit beside each other.
7. As the user on a narrow screen, I want the panel to lie over the list, so that it stays readable.
8. As the user, I want to see the counterparty, amount, account and date at the top, so that I recognize the transaction at once.
9. As the user, I want to see the status, booking date and value date, so that I understand when the money moved.
10. As the user, I want an explanation on a pending entry, so that I know why the balance does not include it yet.
11. As the user, I want to see the counterparty's name, IBAN and the full purpose, so that I can identify an unclear transaction.
12. As the user, I want to copy an IBAN with one click, so that I can use it in my banking app.
13. As the user, I want to be told when the bank gave no IBAN, so that I do not mistake it for an error.
14. As the user, I want to change the category in the panel, so that I can correct it while I see the details.
15. As the user, I want to see whether I or the AI assigned the category, and with what confidence, so that I know how far to trust it.
16. As the user, I want to confirm an uncertain categorization with "Passt", so that it counts as my own choice.
17. As the user, I want to show the original statement row, so that I can compare the entry with the bank's data.
18. As the user, I want to see the internal number, so that I can refer to an entry unambiguously.

### Details of a transfer

19. As the user, I want a transfer listed once and named "Umbuchung" with "Girokonto an Tagesgeld", so that I see both accounts at a glance.
20. As the user, I want a transfer's amount without a sign unless I filter by one of its accounts, so that it does not look like an expense.
21. As the user, I want a section "Sender" directly above a section "Empfänger", each with account, IBAN, booking date and value date, so that I can compare the two sides.
22. As the user, I want status and purpose shown once if both sides agree, and per account if they differ, so that nothing is hidden or repeated.
23. As the user, I want the original rows in tabs named after the two accounts, so that I can switch between them.
24. As the user, I want to be told which account's statement is still missing for a half-known transfer, so that I know what to import.
25. As the user, I want to be reminded that transfers have no category and do not count in the report, so that I do not look for them there.
26. As the user, I want to keep selecting transfers in the list, so that I can still merge half-known ones.

### Stepping through the list

27. As the user, I want buttons for the previous and next entry and to see the position, such as "3 von 120", so that I can review many entries in a row.
28. As the user, I want "next" to load further entries when the loaded ones end, so that I can step through the whole list.
29. As the user, I want an entry to stay open when a change removes it from the filtered list, so that I see the result of my change.
30. As the user, I want "next" to open the entry that took its place and "previous" the one before it, so that I can confirm uncertain categorizations one after another.

### Sorting and filters

31. As the user, I want to sort by date, counterparty, account, category or amount by clicking the column's heading, so that I find entries faster.
32. As the user, I want a second click to reverse the order, so that I can see either end first.
33. As the user, I want to see which column is sorted and in which direction, also with a screen reader, so that I understand the order.
34. As the user, I want sorting to cover all matches and not just the loaded ones, so that the largest expense really comes first.
35. As the user, I want entries without a category last when sorting by category, so that they do not get in the way.
36. As the user, I want the newest entries first unless I choose otherwise, so that the list opens as before.
37. As the user, I want to filter by income, expenses or transfers, so that I see only one kind.
38. As the user, I want these to mean the same as in the monthly report, so that the two pages never contradict each other.
39. As the user, I want to filter by several accounts at once, so that I can look at some of them together.
40. As the user, I want to filter by a parent category without its subcategories, so that I find what is not sorted in more finely.
41. As the user, I want the address to hold filters, order and open entry, so that a reload or bookmark shows the same.
42. As the user, I want to reset all filters at once, so that I get back to the full list.

### Jump from the monthly report

43. As the user, I want to click a category's amount in a month, so that I see its transactions, including refunds and subcategories.
44. As the user, I want to click a subcategory's amount, so that I see only its transactions.
45. As the user, I want to click an amount of "Ohne Unterkategorie", so that I see what is assigned to the parent itself.
46. As the user, I want to click an amount of "Ohne Kategorie", so that I see the uncategorized income or expenses behind it.
47. As the user, I want to click an amount of "Einnahmen" or "Ausgaben", so that I see everything that counts toward it.
48. As the user, I want to click an amount under "Gesamt", so that I see the whole year.
49. As the user, I want the list to add up to the amount I clicked, so that I can trust the report.
50. As the user, I want accounts hidden in the report to be left out of the list as well, so that the figures match.
51. As the user, I want Back to return to the report with the same year and accounts in one step, so that I can check the next figure.
52. As the user, I want to reach the amounts with the keyboard and hear where they lead, so that the report works without a mouse.

## Implementation Decisions

### Income and expense

- Income and expense mean the same everywhere. A transaction with a category is income if its top-level category, including subcategories, has a sum above zero in the calendar month of the booking date; otherwise it is an expense. A transaction without a category is income if its amount is above zero, otherwise an expense. Transfers are neither.
- The sum covers whole calendar months, pending transactions and the accounts selected in the filter, or all accounts if none is selected. Search, dates, category and the other filters never influence it.
- The report's calculation stays as it is. The list must agree with it.

### Transaction list endpoint

- The account filter accepts several accounts by repeating the parameter. None means all.
- A new type filter accepts income, expense or transfer.
- A new option restricts the category filter to the category itself, without its subcategories.
- New parameters set the sort column (date, counterparty, account, category or amount) and direction. An unknown type or column is refused as invalid input. The default is date, newest first.
- Ties are resolved by newest booking date and then by the internal number, so that the order is stable when more entries are loaded.
- Entries without a category, including transfers, come last in both directions when sorting by category.
- A transfer is still listed once, seen from a selected account, otherwise from the sender if that side matches. The list also needs the names of sender and recipient.
- A transfer's amount has a sign only if exactly one of its accounts is selected. Without an account filter, or with both accounts selected, it is shown without one.
- Sorting uses what the row shows: a transfer sorts as "Umbuchung" by counterparty, by its sender by account, and by the amount as displayed. A transaction's amount sorts by its signed value.
- Searching for "Umbuchung" finds transfers. The search otherwise works as before.

### Details endpoint

- A new endpoint returns one movement of the logged-in user by its number, or 404 with a German message, also if it belongs to another user.
- It returns the category, who assigned it, the confidence and whether it is uncertain, plus one or two sides. Each side has the account's name and IBAN, booking date, value date, pending status, amount, counterparty, counterparty IBAN, purpose and the original row. The original row is null while no statement has shown that side.
- For a transfer, the sender comes first.
- No schema change is needed. All of this is already stored.

### Detail panel

- Layout, texts and narrow-screen behaviour follow the design, built with Mantine and the existing theme.
- The original row lists numbered columns, "Spalte 1" and so on, because the column names are not stored. Empty cells show "leer".
- A half-known transfer has only the tab of the known side, followed by "Noch kein Kontoauszug von … enthält diese Umbuchung." The unknown side shows the dates taken over from the known one.
- A transaction can also lack an original row, if it remained after the other account of a half-known transfer was deleted. The panel then says that no statement of the account contains it yet.
- An account without an IBAN shows "Nicht hinterlegt" and no copy button.
- Copying must work over plain HTTP, which is how the app is deployed. Browsers offer the modern clipboard interface only over HTTPS or on localhost, so a fallback is needed.
- Changing or confirming a category in the panel behaves as in the list, and both show the new state.
- If the open entry leaves the filtered list, the position reads "Nicht in der gefilterten Liste". The arrows then use the entry's former position.
- If the address opens an entry that is not among the loaded ones while more could be loaded, the panel shows no position and disables the arrows.
- If the entry no longer exists, for example after a merge, the panel shows the endpoint's message and can be closed.

### Address

- On the transaction list, the address holds all filters, the order and the open entry. On the report, it holds the year and the hidden accounts. Defaults are left out. The existing links with `uncertain` and `uncategorized` keep working.
- Changes on a page replace the current history entry. Only moving between pages adds one. The panel is therefore closed with its button or Escape, not with Back.

### Filters in the list

- "Typ" is a single choice between Einnahmen, Ausgaben and Umbuchungen, and can be cleared.
- "Konto" becomes a multiple choice.
- "Kategorie" gains an entry such as "Lebensmittel (ohne Unterkategorie)" directly below each parent that has subcategories. The menus that assign a category do not get it.

### Monthly report

- The report additionally returns the ids of its categories and subcategories.
- Every amount is a link, except "–" and the whole "Übrig" row. This also holds for a "–" whose transactions cancel each other out.
- A link sets the first and last day of the month, or of the year under "Gesamt", and the visible accounts if any are hidden. All other filters start empty and the order is the default.

| Row | Additional filters |
| --- | --- |
| Category | the category with its subcategories |
| Subcategory | the subcategory |
| Ohne Unterkategorie | the parent without its subcategories |
| Ohne Kategorie, among income or expenses | uncategorized, and the type income or expense |
| Einnahmen, Ausgaben | the type income or expense |

- Links are real links with an accessible name that states the row, the period and the amount.

## Testing Decisions

- Good tests check what a user of the app can observe, not how a query is built.
- The only seam is the HTTP API, which all existing backend tests of this kind already use: they import a statement, send requests and check the answers against a real database. Prior art: the tests of the monthly report, transfers, pending movements and categorization, and their shared request helpers.
- The central test compares report and list: for each kind of clickable row, by month and by year, the transactions behind the cell add up to its amount. Its data includes a refund, subcategories with a surplus in one month and a deficit in another, uncategorized transactions of both signs, a pending transaction, a transfer and a hidden account.
- Further tests of the list: every sort column in both directions, entries without a category last, order across the page limit, several accounts, a parent without its subcategories, the type with a date range shorter than a month, the sign of a transfer's amount, and refusal of unknown values.
- Tests of the details: a transaction, a complete transfer with different dates per side, a half-known transfer, and 404 for an unknown number and for another user's entry.
- The frontend has no test setup, and this feature does not add one. The type check and build must pass, and these are checked in the browser: opening and stepping, an entry leaving the filter, keyboard and focus, reload, Back to the report, copying over plain HTTP, the narrow layout and dark mode.

## Out of Scope

- A jump from the "Übrig" row or from the chart
- Selecting several types or several categories at once
- Sorting by more than one column
- Showing the sum of the filtered list
- The bank's own column names in the original row
- Editing anything but the category in the panel
- Splitting a transfer, and any change to merging or importing
- Frontend test infrastructure

## Further Notes

Intended differences from the design:

- Transfers keep their checkboxes. The design has none, but merging half-known transfers needs them.
- Half-known transfers keep the badge "Unvollständige Umbuchung" in the category column, so that the user can find those to merge. Other transfers show "Keine Kategorie" as designed.
- The arrows keep working when the open entry leaves the filtered list. The design disables them.
- Sortable headings, the "Typ" filter, the multiple choice of accounts and the links in the report are not in the design. They follow the existing look.

All code follows `docs/agents/code-guidelines.md`.
