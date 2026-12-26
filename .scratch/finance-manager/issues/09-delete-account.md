# 09: Delete an account

Status: ready-for-agent
Blocked by: 06

Spec: [spec.md](../spec.md), sections: Deleting an account

## Goal

The user deletes an account without changing the balance of any other account.

## Acceptance criteria

- [ ] The warning states how many transactions will be deleted and how many transfers converted
- [ ] Transfers become uncategorized transactions on the other account
- [ ] If the other account's statement had not confirmed the movement, a later import matches it instead of adding it again
- [ ] Creating the deleted account again turns those transactions back into transfers
