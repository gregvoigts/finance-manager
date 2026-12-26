# 08: Merge entries into a transfer

Status: resolved
Blocked by: 07

Spec: [spec.md](../spec.md), sections: Transfers

## Goal

The user selects two entries that belong together and merges them into one transfer.

## Acceptance criteria

- [x] Two transactions, or two half-known transfers, can be merged, with no date limit
- [x] Unequal amounts, equal directions, the same account, or half-known transfers that do not complete each other are refused with a reason
- [x] Balances are correct after merging two half-known transfers
- [x] Importing both statements again after a merge adds nothing
