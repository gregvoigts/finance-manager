# 03: Accounts and reported balances

Status: ready-for-agent
Blocked by: 02

Spec: [spec.md](../spec.md), sections: Accounts, Balances, Views (overview)

## Goal

The user creates and renames accounts by hand and sees their balances on the overview.

## Acceptance criteria

- [ ] An account needs a name, a reported balance and its date; the IBAN is optional
- [ ] A duplicate IBAN is refused, ignoring spaces and case
- [ ] Further reported balances can be added; the newest is authoritative
- [ ] The overview shows each account and the total
- [ ] A test shows that one user cannot read or change another user's accounts
