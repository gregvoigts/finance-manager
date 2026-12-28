# 01: Filters in the address, with several accounts

Status: resolved
Blocked by: None (can start immediately)

Spec: [spec.md](../spec.md), sections: Transaction list endpoint, Address, Filters in the list

## What to build

The transaction list keeps its filters when the user reloads the page or opens a bookmark. The user can filter by several accounts at once, and by a parent category without its subcategories.

## Acceptance criteria

- [x] The address holds all filters of the list and leaves out defaults; a reload shows the same list
- [x] Changing a filter replaces the current history entry, so one Back leaves the page
- [x] Typing in the search stays fluent and does not send a request for every key
- [x] The existing links with `uncertain` and `uncategorized` still work, and "Filter zurücksetzen" clears everything
- [x] "Konto" is a multiple choice; no selection means all accounts
- [x] A transfer between two selected accounts is listed once
- [x] "Kategorie" has an entry such as "Lebensmittel (ohne Unterkategorie)" directly below each parent with subcategories; the menus that assign a category do not
- [x] API tests cover several accounts and a parent without its subcategories
