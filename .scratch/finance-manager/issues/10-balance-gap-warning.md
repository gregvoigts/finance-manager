# 10: Balance gap warning

Status: ready-for-agent
Blocked by: 06

Spec: [spec.md](../spec.md), sections: Balances, Summary

## Goal

The user is told when movements are missing between two reported balances.

## Acceptance criteria

- [ ] The account and the import summary show the difference and period
- [ ] The warning disappears once the missing statement is imported
- [ ] Pending movements do not affect the check; transfers count on both accounts
- [ ] Reported balances entered by hand are checked too
