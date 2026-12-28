# 03: Merge movements that exist twice when adding an IBAN

**What to build:** If the statements of both accounts were imported before the IBAN was added, the same movement exists twice. Adding the IBAN now merges the two into one complete transfer, so the balance is correct without merging by hand.

Spec: [spec.md](../spec.md), section: Adding an IBAN

**Blocked by:** 02

**Status:** ready-for-agent

- [ ] A transaction converted by adding the IBAN and the matching half-known transfer from the other statement become one transfer
- [ ] They match only with the same two accounts, equal amounts, the same direction of transfer and booking dates at most 5 days apart; 6 days apart they stay separate
- [ ] If several match, the nearest date wins, and each entry is used once
- [ ] The merged transfer shows both sides as their own statements did, and the balances of both accounts are correct
- [ ] Importing both statements again adds nothing
- [ ] Entries without a match stay half-known and can still be merged by hand
- [ ] Half-known transfers that do not involve the added IBAN are not merged with each other
