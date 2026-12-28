# 04: Transfers in the list as designed

Status: resolved
Blocked by: 01

Spec: [spec.md](../spec.md), sections: Transaction list endpoint, Further Notes

## What to build

A transfer is recognizable in the list as a movement between two of the user's accounts, not as an expense of one of them.

## Acceptance criteria

- [x] A transfer's row is named "Umbuchung" and shows the accounts as "Girokonto an Tagesgeld", sender first, whichever account is filtered
- [x] Its amount has a sign only if exactly one of its accounts is selected in the filter
- [x] Its category column shows "Keine Kategorie", or the badge "Unvollständige Umbuchung" if it is half-known
- [x] Searching for "Umbuchung" finds transfers; both account names, purposes and IBANs are still found
- [x] Transfers can still be selected, described in the selection bar and merged
- [x] API tests cover the names of sender and recipient, the sign and the search
