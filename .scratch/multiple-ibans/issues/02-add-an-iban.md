# 02: Add an IBAN and recognize it when importing

**What to build:** The user adds further IBANs to an account on the accounts page. Existing transactions with such an IBAN become transfers, and imports treat all IBANs of an account alike, whichever statement comes first.

Spec: [spec.md](../spec.md), sections: API, Import, Adding an IBAN, User interface

**Blocked by:** 01

**Status:** ready-for-agent

- [ ] "IBANs verwalten" opens a dialog with the account's IBANs, a field to add one and the note about lost categories; it stays open after adding and shows the new state and any error
- [ ] An IBAN can be added to an account with several, one or none; spaces and case do not matter
- [ ] An invalid IBAN, one the user already has on any account, and an unknown or another user's account are refused with 400, 409 and 404; of simultaneous requests for the same IBAN only one succeeds
- [ ] Transactions of the user's other accounts with the added IBAN become transfers without a category, and balances are correct; an import running at the same time misses none
- [ ] The account's own transactions that name the added IBAN stay transactions
- [ ] A statement is assigned to the account by any of its IBANs
- [ ] If deposits and withdrawals name different IBANs of an account, either import order gives one transfer each, and importing both statements again adds nothing
- [ ] Transfers merged by hand and transactions left over from a deleted account are still recognized
- [ ] The hint for an account without an IBAN says that one can be added later
- [ ] The dialog was checked in the running app, including by keyboard
