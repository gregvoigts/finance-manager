# 01: Store and show a list of IBANs per account

**What to build:** Groundwork without a new function for the user. Each account holds a list of IBANs instead of a single one, and the accounts page and the detail panel show that list. Imports and transfers work as before.

Spec: [spec.md](../spec.md), sections: Data, API, User interface

**Blocked by:** None (can start immediately)

**Status:** ready-for-agent

- [ ] A migration moves every existing IBAN; checked once by hand with a database from before the change that has accounts with and without an IBAN
- [ ] The database keeps an IBAN unique per user, also for simultaneous requests; two users can register the same one
- [ ] The account overview and the details of an entry return a list of IBANs in the order they were added, empty for an account without any
- [ ] Creating an account, by hand or during an import, still takes at most one IBAN and refuses invalid and duplicate ones as before
- [ ] Deleting an account deletes its IBANs, which can then be used again
- [ ] The accounts page shows all IBANs, or "Ohne IBAN"
- [ ] The detail panel shows all IBANs of each account, each with a copy button whose accessible name tells them apart
- [ ] The existing tests pass, changed only where the API now returns a list
