# 10: Balance gap warning

Status: resolved
Blocked by: 06

Spec: [spec.md](../spec.md), sections: Balances, Summary

## Goal

The user is told when movements are missing between two reported balances.

## Acceptance criteria

- [x] The account and the import summary show the difference and period
- [x] The warning disappears once the missing statement is imported
- [x] Pending movements do not affect the check; transfers count on both accounts
- [x] Reported balances entered by hand are checked too
