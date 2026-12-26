# 06: Automatic transfers

Status: resolved
Blocked by: 05

Spec: [spec.md](../spec.md), sections: Matching step 3, Transfers, Pending movements, Accounts; ADR 0001

## Goal

Money moved between two registered accounts is stored once and shown in both accounts.

## Acceptance criteria

- [x] Importing either side first, then the other, then both again leaves exactly one transfer
- [x] Each side keeps its own dates, status and original row values
- [x] A half-known transfer counts toward both accounts, using the known side's dates and status
- [x] The 5-day limit and the nearest-date rule are tested
- [x] If a pending side is dropped, the transfer is deleted when no other side is known; otherwise only that side becomes unknown
- [x] Creating an account, by hand or during import, converts matching old transactions into transfers
- [x] With an account filter, the list shows the direction for that account
- [x] The import summary counts transfers
