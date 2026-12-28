# 04: Remove an IBAN

**What to build:** The user removes an IBAN from an account, for example after a typing error. Transfers that only this IBAN caused become transactions again; those confirmed by both statements stay.

Spec: [spec.md](../spec.md), sections: API, Removing an IBAN, User interface

**Blocked by:** 02

**Status:** ready-for-agent

- [x] Each IBAN in the dialog has a button to remove it, with an accessible name that tells them apart
- [x] Removing asks for confirmation and says that incomplete transfers with this IBAN become transactions without a category
- [x] A transfer whose other side names this IBAN, and whose side on this account no statement has shown, becomes a transaction of the other account without a category; balances are correct
- [x] Complete transfers stay, and so do half-known ones that name another IBAN of the account
- [x] The last IBAN can be removed; the account then behaves like one without an IBAN
- [x] A removed IBAN can be added again, to the same or another account
- [x] An unknown IBAN and an unknown or another user's account are refused with 404
- [x] The dialog was checked in the running app, including by keyboard
