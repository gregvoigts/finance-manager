# 07: Categories and manual categorization

Status: ready-for-agent
Blocked by: 06

Spec: [spec.md](../spec.md), sections: Categories, Views (transactions)

## Goal

The user manages categories and assigns them to transactions.

## Acceptance criteria

- [ ] A new user, and an admin who already exists, gets about ten starter categories
- [ ] A category can be created, renamed, moved and deleted; a third level is refused
- [ ] Deleting a category in use asks first, then leaves its transactions uncategorized and moves subcategories to the top level
- [ ] Transfers cannot have a category; a transaction loses its category when it becomes a transfer
- [ ] The category is kept when a pending transaction is booked
- [ ] The list can be filtered by category and by uncategorized
- [ ] The data records whether the user or the AI set a category
