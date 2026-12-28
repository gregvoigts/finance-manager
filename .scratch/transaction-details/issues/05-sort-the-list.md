# 05: Sort the list

Status: resolved
Blocked by: 01, 04

Spec: [spec.md](../spec.md), sections: Transaction list endpoint, Address

## What to build

The user sorts the list by clicking the heading of Datum, Gegenüber, Konto, Kategorie or Betrag. A second click reverses the order.

## Acceptance criteria

- [x] Sorting covers all matches, not only the loaded ones, and the order stays stable when more entries are loaded
- [x] Ties are resolved by newest booking date, then by internal number
- [x] Entries without a category, including transfers, come last in both directions when sorting by category
- [x] Amounts sort by signed value; transfers sort by what their row shows
- [x] The newest entries come first by default; any other order is kept in the address
- [x] The headings work with the keyboard and show and announce the current order
- [x] The endpoint refuses an unknown column
- [x] API tests cover every column in both directions and the order across the page limit
