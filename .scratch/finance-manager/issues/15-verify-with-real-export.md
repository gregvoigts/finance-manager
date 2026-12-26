# 15: Verify with real exports

Status: ready-for-human
Blocked by: 08, 10

Spec: [spec.md](../spec.md), sections: To verify with a real export

## Goal

The owner imports real statements from two accounts and checks the format assumptions. Real statements stay out of the repository.

## Acceptance criteria

- [ ] The `Status` text of pending rows, and the fields that change on booking, are known
- [ ] It is known whether the reported balance excludes pending movements
- [ ] It is known whether bookings later on the reported balance's day cause false gap warnings
- [ ] Both sides of a transfer are recognized as one
- [ ] The spec is corrected, and a ticket is created for each wrong assumption
